using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Constrained Delaunay triangulation: incremental Bowyer-Watson insertion, then
	/// edge flips to force the boundary lines in, then an inside/outside flood fill.
	/// </summary>
	public class Triangulator
	{
		public class Triangle
		{
			public int[] V = new int[3];       // counter-clockwise
			public Triangle[] N = new Triangle[3]; // N[i] is across the edge opposite V[i]
			public bool Dead;
			public bool Inside;
			public int Label;
		}

		public readonly List<Pt> Points = new List<Pt>();
		private readonly List<Triangle> triangles = new List<Triangle>();
		private Triangle last;
		private readonly Dictionary<long, int> pointlookup = new Dictionary<long, int>();
		private Triangle[] incident;

		public static long EdgeKey(int a, int b)
		{
			if(a > b) { int t = a; a = b; b = t; }
			return ((long)a << 32) | (uint)b;
		}

		private static long PointKey(Pt p)
		{
			return ((long)Math.Round(p.X * 16) << 32) ^ (uint)(long)Math.Round(p.Y * 16);
		}

		/// <summary>The bounds must strictly contain every point that will be added.</summary>
		public Triangulator(Pt min, Pt max)
		{
			double m = Math.Max(max.X - min.X, max.Y - min.Y) + 256;
			Points.Add(new Pt(min.X - m, min.Y - m));
			Points.Add(new Pt(max.X + m, min.Y - m - 1));
			Points.Add(new Pt(max.X + m + 1, max.Y + m));
			Points.Add(new Pt(min.X - m - 1, max.Y + m + 1));

			Triangle a = Make(0, 1, 2), b = Make(0, 2, 3);
			a.N[1] = b;
			b.N[2] = a;
			last = a;
		}

		private Triangle Make(int a, int b, int c)
		{
			Triangle t = new Triangle();
			t.V[0] = a; t.V[1] = b; t.V[2] = c;
			triangles.Add(t);
			return t;
		}

		private bool InCircle(Triangle t, Pt p)
		{
			Pt a = Points[t.V[0]] - p, b = Points[t.V[1]] - p, c = Points[t.V[2]] - p;
			double det = (a.X * a.X + a.Y * a.Y) * (b.X * c.Y - c.X * b.Y)
				- (b.X * b.X + b.Y * b.Y) * (a.X * c.Y - c.X * a.Y)
				+ (c.X * c.X + c.Y * c.Y) * (a.X * b.Y - b.X * a.Y);
			return det > 1e-6;
		}

		private Triangle Locate(Pt p)
		{
			Triangle t = last;
			for(int guard = 0; guard < triangles.Count + 16; guard++)
			{
				bool moved = false;
				for(int i = 0; i < 3; i++)
				{
					Pt a = Points[t.V[(i + 1) % 3]], b = Points[t.V[(i + 2) % 3]];
					if(Pt.Orient(a, b, p) < 0 && t.N[i] != null) { t = t.N[i]; moved = true; break; }
				}
				if(!moved) return t;
			}

			// Walking failed (degenerate input); fall back to a full search
			foreach(Triangle c in triangles)
			{
				if(c.Dead) continue;
				if(Pt.Orient(Points[c.V[0]], Points[c.V[1]], p) >= 0 &&
					Pt.Orient(Points[c.V[1]], Points[c.V[2]], p) >= 0 &&
					Pt.Orient(Points[c.V[2]], Points[c.V[0]], p) >= 0) return c;
			}
			return t;
		}

		/// <summary>Adds a point and returns its index. Coincident points share an index.</summary>
		public int Add(Pt p)
		{
			int existing;
			long key = PointKey(p);
			if(pointlookup.TryGetValue(key, out existing)) return existing;

			int index = Points.Count;
			Points.Add(p);
			pointlookup[key] = index;

			Triangle start = Locate(p);
			List<Triangle> cavity = new List<Triangle> { start };
			HashSet<Triangle> incavity = new HashSet<Triangle> { start };

			// A point lying exactly on an edge belongs to both neighbouring triangles
			for(int i = 0; i < 3; i++)
			{
				Triangle n = start.N[i];
				if(n != null && Pt.Orient(Points[start.V[(i + 1) % 3]], Points[start.V[(i + 2) % 3]], p) == 0 && incavity.Add(n))
					cavity.Add(n);
			}

			for(int c = 0; c < cavity.Count; c++)
			{
				foreach(Triangle n in cavity[c].N)
				{
					if(n != null && !incavity.Contains(n) && InCircle(n, p))
					{
						incavity.Add(n);
						cavity.Add(n);
					}
				}
			}

			// Re-triangulate the cavity as a fan around the new point
			Dictionary<int, Triangle> bystart = new Dictionary<int, Triangle>();
			Dictionary<int, Triangle> byend = new Dictionary<int, Triangle>();
			List<Triangle> fresh = new List<Triangle>();
			foreach(Triangle t in cavity)
			{
				for(int i = 0; i < 3; i++)
				{
					Triangle n = t.N[i];
					if(n != null && incavity.Contains(n)) continue;

					int a = t.V[(i + 1) % 3], b = t.V[(i + 2) % 3];
					Triangle nt = Make(a, b, index);
					nt.N[2] = n;
					if(n != null)
					{
						for(int j = 0; j < 3; j++)
							if(n.N[j] == t) n.N[j] = nt;
					}
					bystart[a] = nt;
					byend[b] = nt;
					fresh.Add(nt);
				}
				t.Dead = true;
			}

			foreach(Triangle t in fresh)
			{
				Triangle next, prev;
				if(bystart.TryGetValue(t.V[1], out next)) t.N[0] = next; // across edge b-p
				if(byend.TryGetValue(t.V[0], out prev)) t.N[1] = prev;   // across edge p-a
			}

			last = fresh[fresh.Count - 1];
			return index;
		}

		private void BuildIncidence()
		{
			incident = new Triangle[Points.Count];
			foreach(Triangle t in triangles)
			{
				if(t.Dead) continue;
				for(int i = 0; i < 3; i++) incident[t.V[i]] = t;
			}
		}

		private static int IndexOf(Triangle t, int v)
		{
			return t.V[0] == v ? 0 : (t.V[1] == v ? 1 : (t.V[2] == v ? 2 : -1));
		}

		private bool HasEdge(int a, int b)
		{
			Triangle start = incident[a];
			Triangle t = start;

			// Rotate around vertex a
			for(int guard = 0; guard < 512 && t != null; guard++)
			{
				if(IndexOf(t, b) >= 0) return true;
				t = t.N[(IndexOf(t, a) + 1) % 3];
				if(t == start) return false;
			}
			return false;
		}

		// Flip the edge opposite t.V[i]
		private void Flip(Triangle t, int i)
		{
			Triangle u = t.N[i];
			int j = u.N[0] == t ? 0 : (u.N[1] == t ? 1 : 2);

			int p = t.V[i], a = t.V[(i + 1) % 3], b = t.V[(i + 2) % 3], q = u.V[j];
			Triangle tbp = t.N[(i + 1) % 3];  // across b-p
			Triangle tpa = t.N[(i + 2) % 3];  // across p-a
			Triangle uaq = u.N[(j + 1) % 3];  // across a-q
			Triangle uqb = u.N[(j + 2) % 3];  // across q-b

			t.V[0] = p; t.V[1] = a; t.V[2] = q;
			t.N[0] = uaq; t.N[1] = u; t.N[2] = tpa;
			u.V[0] = q; u.V[1] = b; u.V[2] = p;
			u.N[0] = tbp; u.N[1] = t; u.N[2] = uqb;

			Relink(uaq, u, t);
			Relink(tbp, t, u);

			incident[p] = t; incident[a] = t; incident[q] = t; incident[b] = u;
		}

		private static void Relink(Triangle n, Triangle from, Triangle to)
		{
			if(n == null) return;
			for(int k = 0; k < 3; k++)
				if(n.N[k] == from) n.N[k] = to;
		}

		/// <summary>Forces the edge a-b into the triangulation. Returns false if that was impossible.</summary>
		public bool Constrain(int a, int b)
		{
			if(a == b) return true;
			if(incident == null) BuildIncidence();
			Pt pa = Points[a], pb = Points[b];

			for(int guard = 0; guard < 2000; guard++)
			{
				if(HasEdge(a, b)) return true;

				// Find a flippable edge that crosses a-b
				bool flipped = false;
				Triangle fallbacktri = null;
				int fallbackedge = 0;
				foreach(Triangle t in Crossing(a, b))
				{
					for(int i = 0; i < 3 && !flipped; i++)
					{
						Triangle u = t.N[i];
						if(u == null) continue;
						int c = t.V[(i + 1) % 3], d = t.V[(i + 2) % 3];
						if(!Pt.SegmentsCross(pa, pb, Points[c], Points[d])) continue;

						int j = u.N[0] == t ? 0 : (u.N[1] == t ? 1 : 2);
						int p = t.V[i], q = u.V[j];
						if(!Pt.SegmentsCross(Points[p], Points[q], Points[c], Points[d])) continue; // not convex

						// Prefer flips that remove the crossing outright
						if(!Pt.SegmentsCross(pa, pb, Points[p], Points[q]))
						{
							Flip(t, i);
							flipped = true;
						}
						else if(fallbacktri == null || (guard & 1) == 0)
						{
							fallbacktri = t;
							fallbackedge = i;
						}
					}
					if(flipped) break;
				}

				if(!flipped)
				{
					if(fallbacktri == null) return HasEdge(a, b);
					Flip(fallbacktri, fallbackedge);
				}
			}
			return false;
		}

		// Triangles crossed by the segment a-b
		private IEnumerable<Triangle> Crossing(int a, int b)
		{
			Pt pa = Points[a], pb = Points[b];
			List<Triangle> result = new List<Triangle>();
			foreach(Triangle t in triangles)
			{
				if(t.Dead) continue;
				for(int i = 0; i < 3; i++)
				{
					if(Pt.SegmentsCross(pa, pb, Points[t.V[(i + 1) % 3]], Points[t.V[(i + 2) % 3]]))
					{
						result.Add(t);
						break;
					}
				}
			}
			return result;
		}

		/// <summary>Marks each triangle inside or outside by counting constraint crossings from the outer corners.</summary>
		public List<Triangle> Classify(HashSet<long> constraints)
		{
			Dictionary<Triangle, bool> seen = new Dictionary<Triangle, bool>();
			Queue<Triangle> queue = new Queue<Triangle>();
			foreach(Triangle t in triangles)
			{
				if(!t.Dead && (t.V[0] < 4 || t.V[1] < 4 || t.V[2] < 4))
				{
					seen[t] = false;
					queue.Enqueue(t);
				}
			}

			while(queue.Count > 0)
			{
				Triangle t = queue.Dequeue();
				for(int i = 0; i < 3; i++)
				{
					Triangle n = t.N[i];
					if(n == null || seen.ContainsKey(n)) continue;
					bool crossing = constraints.Contains(EdgeKey(t.V[(i + 1) % 3], t.V[(i + 2) % 3]));
					seen[n] = seen[t] ^ crossing;
					queue.Enqueue(n);
				}
			}

			List<Triangle> inside = new List<Triangle>();
			foreach(Triangle t in triangles)
			{
				bool isinside;
				if(t.Dead || !seen.TryGetValue(t, out isinside) || !isinside) continue;
				t.Inside = true;
				inside.Add(t);
			}
			return inside;
		}
	}
}
