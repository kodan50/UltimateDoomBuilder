using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	internal class MeshResult
	{
		public Plan Plan = new Plan();
		public List<Face> Faces { get { return Plan.Faces; } }
	}

	/// <summary>Converts a labelled layout into sectors and lines that fit the region exactly.</summary>
	internal class Mesher
	{
		private readonly Layout map;
		private Triangulator tri;
		private readonly Dictionary<long, RegionEdge> constraints = new Dictionary<long, RegionEdge>();
		private readonly Dictionary<long, int[]> constraintdir = new Dictionary<long, int[]>();

		public Mesher(Layout map) { this.map = map; }

		public MeshResult Build(double jitter, bool smooth, Rng rng)
		{
			Triangulate(jitter, rng);

			HashSet<long> keys = new HashSet<long>(constraints.Keys);
			List<Triangulator.Triangle> faces = tri.Classify(keys);

			AssignLabels(faces);
			if(smooth) Smooth(faces);

			MeshResult result = new MeshResult();
			Dictionary<Triangulator.Triangle, int> sectorof = BuildSectors(faces, result.Plan);
			BuildLines(faces, sectorof, result.Plan);
			CheckConnected(faces, result.Plan);
			Simplify(result.Plan);
			Texture(result.Plan);

			foreach(Triangulator.Triangle t in faces)
			{
				int s = sectorof[t];
				if(s != Plan.NoSector)
					result.Faces.Add(new Face { A = tri.Points[t.V[0]], B = tri.Points[t.V[1]], C = tri.Points[t.V[2]], Sector = s });
			}
			return result;
		}

		private void Triangulate(double jitter, Rng rng)
		{
			Pt min = new Pt(map.OriginX - map.Cell, map.OriginY - map.Cell);
			Pt max = new Pt(map.OriginX + (map.W + 1) * map.Cell, map.OriginY + (map.H + 1) * map.Cell);
			tri = new Triangulator(min, max);

			// Boundary lines, subdivided where they cross the grid
			List<int[]> segments = new List<int[]>();
			List<RegionEdge> owners = new List<RegionEdge>();
			foreach(RegionEdge e in map.Input.Edges)
			{
				Pt d = e.B - e.A;
				double len = d.Length;
				if(len < 0.01) continue;

				List<double> cuts = new List<double>();
				AddCrossings(cuts, e.A.X, d.X, map.OriginX);
				AddCrossings(cuts, e.A.Y, d.Y, map.OriginY);
				cuts.Sort();

				int previous = tri.Add(e.A);
				double last = 0, gap = map.Cell * 0.4 / len;
				foreach(double t in cuts)
				{
					if(t - last < gap || 1 - t < gap) continue;
					Pt p = e.A + d * t;
					int index = tri.Add(new Pt(Math.Round(p.X), Math.Round(p.Y)));
					segments.Add(new[] { previous, index });
					owners.Add(e);
					previous = index;
					last = t;
				}
				segments.Add(new[] { previous, tri.Add(e.B) });
				owners.Add(e);
			}

			// The interior lattice
			double margin = map.Cell * 0.55;
			for(int y = 0; y <= map.H; y++)
			{
				for(int x = 0; x <= map.W; x++)
				{
					Pt p = new Pt(map.OriginX + x * map.Cell, map.OriginY + y * map.Cell);
					if(jitter > 0)
					{
						p.X += (rng.NextDouble() * 2 - 1) * jitter * map.Cell;
						p.Y += (rng.NextDouble() * 2 - 1) * jitter * map.Cell;
					}
					p = new Pt(Math.Round(p.X), Math.Round(p.Y));
					if(!map.Contains(p)) continue;

					bool close = false;
					foreach(RegionEdge e in map.Input.Edges)
						if(Pt.SegmentDistance(p, e.A, e.B) < margin) { close = true; break; }
					if(!close) tri.Add(p);
				}
			}

			for(int i = 0; i < segments.Count; i++)
			{
				int a = segments[i][0], b = segments[i][1];
				if(a == b) continue;
				if(!tri.Constrain(a, b))
					throw new InvalidOperationException("The sector outline could not be triangulated. Check it for overlapping or crossing lines.");

				long key = Triangulator.EdgeKey(a, b);
				constraints[key] = owners[i];
				constraintdir[key] = new[] { a, b };
			}
		}

		private void AddCrossings(List<double> cuts, double start, double delta, double origin)
		{
			if(Math.Abs(delta) < 0.01) return;
			double lo = Math.Min(start, start + delta), hi = Math.Max(start, start + delta);
			for(double v = origin + Math.Ceiling((lo - origin) / map.Cell) * map.Cell; v <= hi; v += map.Cell)
				cuts.Add((v - start) / delta);
		}

		private void AssignLabels(List<Triangulator.Triangle> faces)
		{
			// Vertices on doorways, halls and windows: everything touching them stays as it was
			HashSet<int> open = new HashSet<int>();
			foreach(KeyValuePair<long, RegionEdge> c in constraints)
			{
				if(c.Value.Kind == EdgeKind.Wall) continue;
				open.Add((int)(c.Key >> 32));
				open.Add((int)(c.Key & 0xFFFFFFFF));
			}

			foreach(Triangulator.Triangle t in faces)
			{
				Pt a = tri.Points[t.V[0]], b = tri.Points[t.V[1]], c = tri.Points[t.V[2]];
				int cell = map.CellAt(new Pt((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3));
				t.Label = open.Contains(t.V[0]) || open.Contains(t.V[1]) || open.Contains(t.V[2]) ? Layout.Base : map.Label[cell];
			}
		}

		private bool IsConstraint(Triangulator.Triangle t, int i)
		{
			return constraints.ContainsKey(Triangulator.EdgeKey(t.V[(i + 1) % 3], t.V[(i + 2) % 3]));
		}

		// Removes single triangles that stick out of otherwise straight borders
		private void Smooth(List<Triangulator.Triangle> faces)
		{
			foreach(Triangulator.Triangle t in faces)
			{
				if(t.Label > 0 && map.Palette[t.Label].IsDoor) continue;

				for(int i = 0; i < 3; i++)
				{
					Triangulator.Triangle a = t.N[i], b = t.N[(i + 1) % 3];
					if(a == null || b == null || !a.Inside || !b.Inside || IsConstraint(t, i) || IsConstraint(t, (i + 1) % 3)) continue;
					Triangulator.Triangle c = t.N[(i + 2) % 3];
					bool alone = c == null || !c.Inside || c.Label != t.Label;
					// Turning rock into floor is always safe; the reverse could block a route
					if(alone && a.Label == b.Label && a.Label != t.Label && a.Label != Layout.Solid)
					{
						t.Label = a.Label;
						break;
					}
				}
			}
		}

		private Dictionary<Triangulator.Triangle, int> BuildSectors(List<Triangulator.Triangle> faces, Plan plan)
		{
			Dictionary<Triangulator.Triangle, int> sectorof = new Dictionary<Triangulator.Triangle, int>();
			plan.Sectors.Add(map.Palette[0]);

			foreach(Triangulator.Triangle seed in faces)
			{
				if(sectorof.ContainsKey(seed)) continue;
				if(seed.Label <= 0)
				{
					sectorof[seed] = seed.Label == Layout.Solid ? Plan.NoSector : 0;
					continue;
				}

				int sector = plan.Sectors.Count;
				plan.Sectors.Add(map.Palette[seed.Label].Clone());
				Stack<Triangulator.Triangle> stack = new Stack<Triangulator.Triangle>();
				stack.Push(seed);
				sectorof[seed] = sector;
				while(stack.Count > 0)
				{
					Triangulator.Triangle t = stack.Pop();
					for(int i = 0; i < 3; i++)
					{
						Triangulator.Triangle n = t.N[i];
						if(n == null || !n.Inside || n.Label != seed.Label || IsConstraint(t, i) || sectorof.ContainsKey(n)) continue;
						sectorof[n] = sector;
						stack.Push(n);
					}
				}
			}
			return sectorof;
		}

		private void BuildLines(List<Triangulator.Triangle> faces, Dictionary<Triangulator.Triangle, int> sectorof, Plan plan)
		{
			Dictionary<int, int> remap = new Dictionary<int, int>();
			Func<int, int> vertex = v =>
			{
				int index;
				if(!remap.TryGetValue(v, out index))
				{
					index = plan.Vertices.Count;
					plan.Vertices.Add(tri.Points[v]);
					remap[v] = index;
				}
				return index;
			};

			HashSet<long> done = new HashSet<long>();
			foreach(Triangulator.Triangle t in faces)
			{
				int mine = sectorof[t];
				for(int i = 0; i < 3; i++)
				{
					int a = t.V[(i + 1) % 3], b = t.V[(i + 2) % 3]; // this triangle is on the left of a to b
					long key = Triangulator.EdgeKey(a, b);

					RegionEdge owner;
					if(constraints.TryGetValue(key, out owner))
					{
						int[] dir = constraintdir[key];
						// The region lies on the right of the boundary, so it must run b to a
						if(dir[0] != b) continue;
						plan.Lines.Add(new PlanLine { V1 = vertex(b), V2 = vertex(a), Front = mine, SourceId = owner.SourceId });
						continue;
					}

					Triangulator.Triangle n = t.N[i];
					if(n == null || !n.Inside || !done.Add(key)) continue;
					int theirs = sectorof[n];
					if(theirs == mine) continue;

					if(mine == Plan.NoSector)
						plan.Lines.Add(new PlanLine { V1 = vertex(a), V2 = vertex(b), Front = theirs });
					else
						plan.Lines.Add(new PlanLine { V1 = vertex(b), V2 = vertex(a), Front = mine, Back = theirs });
				}
			}
		}

		// Walk the finished floor from one doorway and see whether all the others are reachable
		private void CheckConnected(List<Triangulator.Triangle> faces, Plan plan)
		{
			Dictionary<Triangulator.Triangle, int> component = new Dictionary<Triangulator.Triangle, int>();
			Func<Triangulator.Triangle, bool> walkable = t =>
			{
				if(t.Label == Layout.Solid) return false;
				SectorSpec s = map.Palette[t.Label];
				return s.IsDoor || s.Ceiling - s.Floor >= 56;
			};

			// Points that are part of a wall or of solid rock
			HashSet<int> solid = new HashSet<int>();
			foreach(KeyValuePair<long, RegionEdge> c in constraints)
			{
				if(c.Value.Kind != EdgeKind.Wall && c.Value.Kind != EdgeKind.Special) continue;
				solid.Add((int)(c.Key >> 32));
				solid.Add((int)(c.Key & 0xFFFFFFFF));
			}
			foreach(Triangulator.Triangle t in faces)
				if(!walkable(t))
					foreach(int v in t.V) solid.Add(v);

			int count = 0;
			foreach(Triangulator.Triangle seed in faces)
			{
				if(component.ContainsKey(seed) || !walkable(seed)) continue;
				int id = count++;
				Stack<Triangulator.Triangle> stack = new Stack<Triangulator.Triangle>();
				stack.Push(seed);
				component[seed] = id;
				while(stack.Count > 0)
				{
					Triangulator.Triangle t = stack.Pop();
					for(int i = 0; i < 3; i++)
					{
						Triangulator.Triangle n = t.N[i];
						if(n == null || !n.Inside || component.ContainsKey(n) || IsConstraint(t, i) || !walkable(n)) continue;
						// The player is 32 wide, so cannot squeeze between two solid points that close
						int a = t.V[(i + 1) % 3], b = t.V[(i + 2) % 3];
						if(solid.Contains(a) && solid.Contains(b) && Pt.Distance(tri.Points[a], tri.Points[b]) < 32.5) continue;
						if(Math.Abs(map.Palette[t.Label].Floor - map.Palette[n.Label].Floor) > Layout.MaxStep) continue;
						component[n] = id;
						stack.Push(n);
					}
				}
			}

			// Which areas can each doorway reach?
			Dictionary<int, HashSet<int>> reach = new Dictionary<int, HashSet<int>>();
			foreach(Triangulator.Triangle t in faces)
			{
				for(int i = 0; i < 3; i++)
				{
					RegionEdge owner;
					if(!constraints.TryGetValue(Triangulator.EdgeKey(t.V[(i + 1) % 3], t.V[(i + 2) % 3]), out owner)) continue;
					if(owner.Kind != EdgeKind.Passage && owner.Kind != EdgeKind.Door) continue;
					HashSet<int> set;
					if(!reach.TryGetValue(owner.SourceId, out set)) reach[owner.SourceId] = set = new HashSet<int>();
					int id;
					if(component.TryGetValue(t, out id)) set.Add(id);
				}
			}

			HashSet<int> common = null;
			foreach(HashSet<int> set in reach.Values)
			{
				if(common == null) common = new HashSet<int>(set);
				else common.IntersectWith(set);
			}
			plan.Connected = common == null || reach.Count < 2 || common.Count > 0;
		}

		// Joins runs of collinear pieces into single lines
		private static void Simplify(Plan plan)
		{
			List<PlanLine>[] at = new List<PlanLine>[plan.Vertices.Count];
			for(int i = 0; i < at.Length; i++) at[i] = new List<PlanLine>();
			foreach(PlanLine l in plan.Lines) { at[l.V1].Add(l); at[l.V2].Add(l); }

			HashSet<PlanLine> removed = new HashSet<PlanLine>();
			List<int>[] absorbed = new List<int>[plan.Vertices.Count];
			Dictionary<PlanLine, List<int>> swallowed = new Dictionary<PlanLine, List<int>>();

			for(int v = 0; v < at.Length; v++)
			{
				if(at[v].Count != 2) continue;
				PlanLine a = at[v][0], b = at[v][1];
				if(a.V1 == v) { PlanLine t = a; a = b; b = t; }
				// a must run into v and b out of it
				if(a.V2 != v || b.V1 != v) continue;
				if(a.Front != b.Front || a.Back != b.Back || a.SourceId != b.SourceId) continue;
				if(a.V1 == b.V2) continue;

				List<int> passed;
				if(!swallowed.TryGetValue(a, out passed)) passed = new List<int>();
				List<int> more;
				if(swallowed.TryGetValue(b, out more)) passed.AddRange(more);
				passed.Add(v);

				Pt start = plan.Vertices[a.V1], end = plan.Vertices[b.V2];
				bool straight = true;
				foreach(int p in passed)
					if(Pt.SegmentDistance(plan.Vertices[p], start, end) > 0.8) { straight = false; break; }
				if(!straight) continue;

				int newend = b.V2;
				a.V2 = newend;
				removed.Add(b);
				at[newend][at[newend].IndexOf(b)] = a;
				at[v].Clear();
				swallowed[a] = passed;
			}

			plan.Lines.RemoveAll(l => removed.Contains(l));

			// Drop vertices that are no longer used
			int[] remap = new int[plan.Vertices.Count];
			for(int i = 0; i < remap.Length; i++) remap[i] = -1;
			List<Pt> vertices = new List<Pt>();
			foreach(PlanLine l in plan.Lines)
			{
				foreach(int v in new[] { l.V1, l.V2 })
				{
					if(remap[v] < 0) { remap[v] = vertices.Count; vertices.Add(plan.Vertices[v]); }
				}
				l.V1 = remap[l.V1];
				l.V2 = remap[l.V2];
			}
			plan.Vertices = vertices;
		}

		private static void Texture(Plan plan)
		{
			foreach(PlanLine line in plan.Lines)
			{
				if(line.SourceId >= 0) continue; // existing lines keep their own textures

				SectorSpec front = plan.Sectors[line.Front];
				if(line.Back == Plan.NoSector)
				{
					line.FrontSide.Middle = front.WallTexture;
					if(front.IsDoor) { line.DoorTrack = true; line.LowerUnpegged = true; }
					continue;
				}

				SectorSpec back = plan.Sectors[line.Back];
				if(front.IsDoor && !back.IsDoor)
				{
					// The used side of a door line must face the room
					int v = line.V1; line.V1 = line.V2; line.V2 = v;
					int s = line.Front; line.Front = line.Back; line.Back = s;
					SectorSpec t = front; front = back; back = t;
				}
				if(back.IsDoor && !front.IsDoor) line.DoorUse = true;

				if(front.Floor < back.Floor) line.FrontSide.Lower = back.LowerTexture;
				else if(back.Floor < front.Floor) line.BackSide.Lower = front.LowerTexture;

				bool sky = front.CeilingTexture == "F_SKY1" && back.CeilingTexture == "F_SKY1";
				if(!sky)
				{
					if(front.Ceiling > back.Ceiling) line.FrontSide.Upper = back.UpperTexture;
					else if(back.Ceiling > front.Ceiling) line.BackSide.Upper = front.UpperTexture;
				}
			}

			AlignWalls(plan);
		}

		// Runs the wall texture continuously along each stretch of new one-sided wall
		private static void AlignWalls(Plan plan)
		{
			Dictionary<int, PlanLine> starting = new Dictionary<int, PlanLine>();
			HashSet<int> ending = new HashSet<int>();
			foreach(PlanLine l in plan.Lines)
			{
				if(l.SourceId >= 0 || l.Back != Plan.NoSector) continue;
				starting[l.V1] = l;
				ending.Add(l.V2);
			}

			HashSet<PlanLine> done = new HashSet<PlanLine>();
			Action<PlanLine> walk = first =>
			{
				double offset = 0;
				PlanLine l = first;
				while(l != null && done.Add(l))
				{
					l.FrontSide.OffsetX = (int)Math.Round(offset) % 256;
					offset += Pt.Distance(plan.Vertices[l.V1], plan.Vertices[l.V2]);
					if(!starting.TryGetValue(l.V2, out l)) l = null;
				}
			};

			foreach(PlanLine l in starting.Values) if(!ending.Contains(l.V1)) walk(l);
			foreach(PlanLine l in starting.Values) walk(l);
		}
	}
}
