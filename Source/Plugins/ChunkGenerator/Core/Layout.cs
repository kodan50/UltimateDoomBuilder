using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// A grid laid over the region. Generators decide what each cell is; the mesher turns
	/// the answers into geometry that follows the real walls.
	/// </summary>
	public class Layout
	{
		public const int Solid = -1;
		public const int Base = 0;
		public const int MaxStep = 24;

		public readonly RegionInput Input;
		public readonly int Cell, W, H;
		public readonly double OriginX, OriginY;
		public readonly bool[] Used;       // touches the region
		public readonly bool[] Inside;     // centre lies in the region
		public readonly bool[] Keep;       // must stay as the original floor
		public readonly double[] EdgeDist;
		public readonly EdgeKind[] NearestKind;
		public readonly int[] Label;
		private readonly byte[] blocked;   // bit 1: wall between this cell and the next in x, bit 2: in y

		public readonly List<SectorSpec> Palette = new List<SectorSpec>();
		private readonly Dictionary<string, int> palettekeys = new Dictionary<string, int>();

		public int Count { get { return W * H; } }

		public Layout(RegionInput input, int cell, int clearance)
		{
			Input = input;
			Cell = cell;

			double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
			foreach(RegionEdge e in input.Edges)
			{
				minx = Math.Min(minx, Math.Min(e.A.X, e.B.X));
				maxx = Math.Max(maxx, Math.Max(e.A.X, e.B.X));
				miny = Math.Min(miny, Math.Min(e.A.Y, e.B.Y));
				maxy = Math.Max(maxy, Math.Max(e.A.Y, e.B.Y));
			}

			OriginX = (Math.Floor(minx / cell) - 1) * cell;
			OriginY = (Math.Floor(miny / cell) - 1) * cell;
			W = (int)Math.Ceiling((maxx - OriginX) / cell) + 1;
			H = (int)Math.Ceiling((maxy - OriginY) / cell) + 1;

			Used = new bool[Count];
			Inside = new bool[Count];
			Keep = new bool[Count];
			EdgeDist = new double[Count];
			NearestKind = new EdgeKind[Count];
			Label = new int[Count];
			blocked = new byte[Count];

			Palette.Add(new SectorSpec
			{
				Floor = input.Floor, Ceiling = input.Ceiling, Light = input.Light,
				FloorTexture = input.FloorTexture, CeilingTexture = input.CeilingTexture,
				WallTexture = input.WallTexture, LowerTexture = input.WallTexture, UpperTexture = input.WallTexture
			});

			for(int i = 0; i < Count; i++)
			{
				Pt c = Center(i);
				double nearest = double.MaxValue;
				foreach(RegionEdge e in input.Edges)
				{
					double d = Pt.SegmentDistance(c, e.A, e.B);
					if(d < nearest) { nearest = d; NearestKind[i] = e.Kind; }

					double keep = KeepRadius(e.Kind, clearance);
					if(keep > 0 && d < keep + cell * 0.5) Keep[i] = true;
				}
				foreach(Obstacle o in input.Obstacles)
					if(Pt.Distance(c, o.Position) < o.Radius + cell) Keep[i] = true;

				EdgeDist[i] = nearest;
				Inside[i] = Contains(c);
				Used[i] = Inside[i] || nearest <= cell;
			}

			// Note which neighbouring cells are separated by a line of the region
			foreach(RegionEdge e in input.Edges)
			{
				int x1 = Math.Max(0, CellX(Math.Min(e.A.X, e.B.X)) - 1), x2 = Math.Min(W - 1, CellX(Math.Max(e.A.X, e.B.X)) + 1);
				int y1 = Math.Max(0, CellY(Math.Min(e.A.Y, e.B.Y)) - 1), y2 = Math.Min(H - 1, CellY(Math.Max(e.A.Y, e.B.Y)) + 1);
				for(int y = y1; y <= y2; y++)
				{
					for(int x = x1; x <= x2; x++)
					{
						int i = y * W + x;
						if(x + 1 < W && Pt.SegmentsCross(Center(i), Center(i + 1), e.A, e.B)) blocked[i] |= 1;
						if(y + 1 < H && Pt.SegmentsCross(Center(i), Center(i + W), e.A, e.B)) blocked[i] |= 2;
					}
				}
			}
		}

		public static double KeepRadius(EdgeKind kind, int clearance)
		{
			switch(kind)
			{
				case EdgeKind.Passage:
				case EdgeKind.Door: return clearance;
				case EdgeKind.Window:
				case EdgeKind.Special: return Math.Min(64, clearance);
				default: return 0;
			}
		}

		public bool Contains(Pt p)
		{
			bool inside = false;
			foreach(RegionEdge e in Input.Edges)
			{
				if((e.A.Y > p.Y) != (e.B.Y > p.Y))
				{
					double x = e.A.X + (p.Y - e.A.Y) / (e.B.Y - e.A.Y) * (e.B.X - e.A.X);
					if(x > p.X) inside = !inside;
				}
			}
			return inside;
		}

		public Pt Center(int i) { return new Pt(OriginX + (i % W + 0.5) * Cell, OriginY + (i / W + 0.5) * Cell); }
		public int CellX(double x) { return (int)Math.Floor((x - OriginX) / Cell); }
		public int CellY(double y) { return (int)Math.Floor((y - OriginY) / Cell); }

		public int CellAt(Pt p)
		{
			int x = Math.Max(0, Math.Min(W - 1, CellX(p.X)));
			int y = Math.Max(0, Math.Min(H - 1, CellY(p.Y)));
			return y * W + x;
		}

		/// <summary>Index of the neighbour in direction 0..3 (E, N, W, S), or -1.</summary>
		public int Neighbor(int i, int dir)
		{
			int x = i % W, y = i / W;
			switch(dir)
			{
				case 0: return x + 1 < W ? i + 1 : -1;
				case 1: return y + 1 < H ? i + W : -1;
				case 2: return x > 0 ? i - 1 : -1;
				default: return y > 0 ? i - W : -1;
			}
		}

		/// <summary>True when no line of the region separates the cell from its neighbour.</summary>
		public bool Linked(int i, int dir)
		{
			int n = Neighbor(i, dir);
			if(n < 0) return false;
			switch(dir)
			{
				case 0: return (blocked[i] & 1) == 0;
				case 1: return (blocked[i] & 2) == 0;
				case 2: return (blocked[n] & 1) == 0;
				default: return (blocked[n] & 2) == 0;
			}
		}

		/// <summary>
		/// Sets the textures for new walls and steps that face the untouched floor, so that
		/// they match the rest of the chunk. The region's existing walls are not affected.
		/// </summary>
		public void SetSurround(string texture)
		{
			Palette[0].WallTexture = Palette[0].LowerTexture = Palette[0].UpperTexture = texture;
		}

		public int Add(SectorSpec spec)
		{
			string key = spec.Key;
			if(key == Palette[0].Key) return Base;

			int index;
			if(!palettekeys.TryGetValue(key, out index))
			{
				index = Palette.Count;
				Palette.Add(spec);
				palettekeys[key] = index;
			}
			return index;
		}

		public bool Walkable(int i)
		{
			if(Label[i] == Solid) return false;
			SectorSpec s = Palette[Label[i]];
			return s.IsDoor || s.Ceiling - s.Floor >= 56;
		}

		public bool CanStep(int from, int dir)
		{
			if(!Linked(from, dir)) return false;
			int to = Neighbor(from, dir);
			if(!Used[to] || !Walkable(from) || !Walkable(to)) return false;
			return Math.Abs(Palette[Label[from]].Floor - Palette[Label[to]].Floor) <= MaxStep;
		}

		/// <summary>One cell just inside each doorway or hall mouth.</summary>
		public List<int> Entrances()
		{
			List<int> result = new List<int>();
			foreach(RegionEdge e in Input.Edges)
			{
				if(e.Kind != EdgeKind.Passage && e.Kind != EdgeKind.Door) continue;

				Pt d = e.B - e.A;
				double len = d.Length;
				if(len < 1) continue;
				Pt normal = new Pt(d.Y / len, -d.X / len); // the region is on the right
				Pt mid = e.A + d * 0.5;
				Pt probe = mid + normal * (Cell * 0.5);
				if(!Contains(probe)) probe = mid + normal * 4;
				int i = CellAt(probe);
				if(Used[i] && !result.Contains(i)) result.Add(i);
			}
			return result;
		}

		public bool[] Flood(int start)
		{
			bool[] seen = new bool[Count];
			if(!Walkable(start)) return seen;
			Queue<int> queue = new Queue<int>();
			queue.Enqueue(start);
			seen[start] = true;
			while(queue.Count > 0)
			{
				int i = queue.Dequeue();
				for(int dir = 0; dir < 4; dir++)
				{
					if(!CanStep(i, dir)) continue;
					int n = Neighbor(i, dir);
					if(!seen[n]) { seen[n] = true; queue.Enqueue(n); }
				}
			}
			return seen;
		}

		/// <summary>Carves paths until every doorway and hall can reach every other.</summary>
		public void Connect()
		{
			List<int> entrances = Entrances();
			if(entrances.Count < 2) return;

			foreach(int target in entrances)
			{
				bool[] reached = Flood(entrances[0]);
				if(!reached[target]) Carve(reached, target);
			}
		}

		// Cheapest path from the reached area to the target, preferring cells that are already open
		private void Carve(bool[] reached, int target)
		{
			int[] cost = new int[Count];
			int[] from = new int[Count];
			for(int i = 0; i < Count; i++) { cost[i] = int.MaxValue; from[i] = -1; }

			SortedDictionary<int, Queue<int>> open = new SortedDictionary<int, Queue<int>>();
			Action<int, int> push = (i, c) =>
			{
				cost[i] = c;
				Queue<int> q;
				if(!open.TryGetValue(c, out q)) open[c] = q = new Queue<int>();
				q.Enqueue(i);
			};

			for(int i = 0; i < Count; i++) if(reached[i]) push(i, 0);

			while(open.Count > 0)
			{
				int c = 0;
				foreach(int key in open.Keys) { c = key; break; }
				Queue<int> q = open[c];
				int i = q.Dequeue();
				if(q.Count == 0) open.Remove(c);
				if(c > cost[i]) continue;
				if(i == target) break;

				for(int dir = 0; dir < 4; dir++)
				{
					if(!Linked(i, dir)) continue;
					int n = Neighbor(i, dir);
					if(!Used[n]) continue;
					int step = (Walkable(n) ? 1 : 6) + (Inside[n] ? 0 : 20) + (EdgeDist[n] < Cell ? 3 : 0);
					if(c + step < cost[n]) { from[n] = i; push(n, c + step); }
				}
			}

			// Widen the route to three cells so that everything can fit along it
			for(int i = target; i >= 0; i = from[i])
			{
				Label[i] = Base;
				int x = i % W, y = i / W;
				for(int dy = -1; dy <= 1; dy++)
				{
					for(int dx = -1; dx <= 1; dx++)
					{
						int nx = x + dx, ny = y + dy;
						if(nx >= 0 && nx < W && ny >= 0 && ny < H) Label[ny * W + nx] = Base;
					}
				}
			}
		}

		/// <summary>Turns open space that cannot be reached from any doorway into solid rock.</summary>
		public void FillPockets()
		{
			List<int> entrances = Entrances();
			bool[] reached = new bool[Count];
			if(entrances.Count > 0)
			{
				foreach(int e in entrances)
				{
					bool[] f = Flood(e);
					for(int i = 0; i < Count; i++) reached[i] |= f[i];
				}
			}
			else
			{
				// A sealed region: keep its largest open area
				bool[] done = new bool[Count];
				int best = 0;
				for(int i = 0; i < Count; i++)
				{
					if(done[i] || !Used[i] || !Walkable(i)) continue;
					bool[] f = Flood(i);
					int size = 0;
					for(int j = 0; j < Count; j++) if(f[j]) { size++; done[j] = true; }
					if(size > best) { best = size; reached = f; }
				}
			}

			for(int i = 0; i < Count; i++)
				if(!reached[i] && !Keep[i] && Label[i] != Solid && Used[i]) Label[i] = Solid;
		}

		/// <summary>Distance in cells from the nearest cell matching the test.</summary>
		public int[] Distance(Func<int, bool> source)
		{
			int[] dist = new int[Count];
			Queue<int> queue = new Queue<int>();
			for(int i = 0; i < Count; i++)
			{
				dist[i] = int.MaxValue;
				if(source(i)) { dist[i] = 0; queue.Enqueue(i); }
			}
			while(queue.Count > 0)
			{
				int i = queue.Dequeue();
				int x = i % W, y = i / W;
				for(int dy = -1; dy <= 1; dy++)
				{
					for(int dx = -1; dx <= 1; dx++)
					{
						int nx = x + dx, ny = y + dy;
						if(nx < 0 || nx >= W || ny < 0 || ny >= H) continue;
						int n = ny * W + nx;
						if(dist[n] > dist[i] + 1) { dist[n] = dist[i] + 1; queue.Enqueue(n); }
					}
				}
			}
			return dist;
		}
	}
}
