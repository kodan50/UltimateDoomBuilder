using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>A line of the existing map.</summary>
	public struct Segment
	{
		public Pt A, B;
		public Segment(Pt a, Pt b) { A = a; B = b; }
	}

	public class ExpansionSettings
	{
		public int Width = 2048, Depth = 2048;
		public int Irregularity = 50; // percent: 0 fills the whole rectangle where there is room
		public int Seed = 1;
	}

	/// <summary>
	/// The outline of a new area in empty space beyond a line, which never comes closer than a
	/// wall's thickness to anything already on the map.
	/// </summary>
	public class Expansion
	{
		public const int Cell = 64, NeckCells = 2, Margin = 16, MaxSize = 8192;

		public Pt OpeningStart, OpeningEnd;      // on the chosen line, in its direction
		public List<List<Pt>> Loops = new List<List<Pt>>(); // sector on the right; the opening itself is left out of its loop
		public double Area;

		/// <param name="a">Start of the line to build from. The new area goes on its left, which is the back of a linedef.</param>
		public static Expansion Build(IList<Segment> map, Pt a, Pt b, ExpansionSettings settings)
		{
			Pt d = b - a;
			double length = d.Length;
			if(Math.Abs(d.X) > 0.01 && Math.Abs(d.Y) > 0.01)
				throw new InvalidOperationException("The line must be straight north-south or east-west.");
			if(length < Cell - 0.01)
				throw new InvalidOperationException("The line must be at least 64 units long.");

			// u runs along the line and v away from it
			Pt u = d * (1 / length), v = new Pt(-u.Y, u.X);
			int opening = length >= 2 * Cell - 0.01 ? 2 : 1;
			double offset = Math.Floor((length - opening * Cell) / 2);
			Pt origin = a + u * offset;

			List<Segment> local = new List<Segment>();
			foreach(Segment s in map)
				local.Add(new Segment(ToLocal(s.A, origin, u, v), ToLocal(s.B, origin, u, v)));

			int half = Math.Max(1, Math.Min(MaxSize, settings.Width) / Cell / 2);
			int minx = -half + opening / 2, width = 2 * half;
			if(minx > 0) minx = 0;
			width = Math.Max(width, opening - minx);
			int height = Math.Max(NeckCells + 1, Math.Min(MaxSize, settings.Depth) / Cell);

			// Which cells are empty space? Row 0 touches the line, so only the way in may use it.
			bool[,] free = new bool[width, height];
			for(int x = 0; x < width; x++)
				for(int y = 1; y < height; y++)
					free[x, y] = !Blocked(local, (x + minx) * Cell, y * Cell, Margin);

			bool[,] neck = new bool[width, height];
			for(int x = 0; x < opening; x++)
			{
				for(int y = 0; y < NeckCells; y++)
				{
					if(Blocked(local, x * Cell, y * Cell, 8))
						throw new InvalidOperationException("There is no room beyond that line: something else on the map is within " + (NeckCells * Cell) + " units of it.");
					free[x - minx, y] = neck[x - minx, y] = true;
				}
			}

			bool[,] used = Choose(free, neck, settings);
			return Trace(used, minx, origin, u, v, opening);
		}

		private static Pt ToLocal(Pt p, Pt origin, Pt u, Pt v)
		{
			Pt r = p - origin;
			return new Pt(r.X * u.X + r.Y * u.Y, r.X * v.X + r.Y * v.Y);
		}

		// Does any line come within the margin of the cell? What lies on or behind the opening line does not count.
		private static bool Blocked(List<Segment> lines, double x, double y, double margin)
		{
			double left = x - margin, right = x + Cell + margin;
			double bottom = Math.Max(y - margin, 0.5), top = y + Cell + margin;
			foreach(Segment s in lines)
			{
				// Clip the line to the box
				double t0 = 0, t1 = 1, dx = s.B.X - s.A.X, dy = s.B.Y - s.A.Y;
				if(Clip(-dx, s.A.X - left, ref t0, ref t1) && Clip(dx, right - s.A.X, ref t0, ref t1) &&
					Clip(-dy, s.A.Y - bottom, ref t0, ref t1) && Clip(dy, top - s.A.Y, ref t0, ref t1)) return true;
			}
			return false;
		}

		private static bool Clip(double p, double q, ref double t0, ref double t1)
		{
			if(Math.Abs(p) < 1e-9) return q > 0;
			double t = q / p;
			if(p < 0) { if(t > t1) return false; if(t > t0) t0 = t; }
			else { if(t < t0) return false; if(t < t1) t1 = t; }
			return t0 < t1;
		}

		// Overlapping halls and rooms, grown out from the way in
		private static bool[,] Choose(bool[,] free, bool[,] neck, ExpansionSettings settings)
		{
			int w = free.GetLength(0), h = free.GetLength(1);
			bool[,] used = (bool[,])neck.Clone();
			int reachable = Count(Reach(free, neck));
			int wanted = reachable * (100 - Math.Max(0, Math.Min(100, settings.Irregularity)) * 6 / 10) / 100;
			Rng rng = new Rng(settings.Seed);

			if(settings.Irregularity <= 0) used = Reach(free, neck);
			else
			{
				int count = Count(used);
				for(int attempt = 0; attempt < 6000 && count < wanted; attempt++)
				{
					int rw = rng.Range(3, 10), rh = rng.Range(3, 10);
					int rx = rng.Next(w) - rw / 2, ry = rng.Next(h) - rh / 2;

					int overlap = 0, added = 0;
					for(int x = Math.Max(0, rx); x < Math.Min(w, rx + rw); x++)
						for(int y = Math.Max(0, ry); y < Math.Min(h, ry + rh); y++)
						{
							if(used[x, y]) overlap++;
							else if(free[x, y]) added++;
						}
					if(overlap < 2 || added == 0) continue;

					for(int x = Math.Max(0, rx); x < Math.Min(w, rx + rw); x++)
						for(int y = Math.Max(0, ry); y < Math.Min(h, ry + rh); y++)
							if(free[x, y]) used[x, y] = true;
					count += added;
				}
			}

			// Cells that only meet at a corner would pinch the outline into a knot
			bool changed = true;
			while(changed)
			{
				changed = false;
				used = Reach(used, neck);
				for(int x = 0; x + 1 < w; x++)
					for(int y = 0; y + 1 < h; y++)
					{
						bool p = used[x, y], q = used[x + 1, y], r = used[x, y + 1], s = used[x + 1, y + 1];
						if(p && s && !q && !r) { if(neck[x + 1, y + 1]) used[x, y] = false; else used[x + 1, y + 1] = false; changed = true; }
						else if(q && r && !p && !s) { if(neck[x, y + 1]) used[x + 1, y] = false; else used[x, y + 1] = false; changed = true; }
					}
			}
			return used;
		}

		// The part of the cells that can be walked to from the neck
		private static bool[,] Reach(bool[,] cells, bool[,] neck)
		{
			int w = cells.GetLength(0), h = cells.GetLength(1);
			bool[,] seen = new bool[w, h];
			Stack<int> todo = new Stack<int>();
			for(int x = 0; x < w; x++)
				for(int y = 0; y < h; y++)
					if(neck[x, y]) { seen[x, y] = true; todo.Push(x + y * w); }

			while(todo.Count > 0)
			{
				int i = todo.Pop(), x = i % w, y = i / w;
				int[,] next = { { x + 1, y }, { x - 1, y }, { x, y + 1 }, { x, y - 1 } };
				for(int n = 0; n < 4; n++)
				{
					int nx = next[n, 0], ny = next[n, 1];
					if(nx < 0 || ny < 0 || nx >= w || ny >= h || seen[nx, ny] || !cells[nx, ny]) continue;
					seen[nx, ny] = true;
					todo.Push(nx + ny * w);
				}
			}
			return seen;
		}

		private static int Count(bool[,] cells)
		{
			int n = 0;
			foreach(bool c in cells) if(c) n++;
			return n;
		}

		// Walks round the chosen cells, keeping them on the right
		private static Expansion Trace(bool[,] used, int minx, Pt origin, Pt u, Pt v, int opening)
		{
			int w = used.GetLength(0), h = used.GetLength(1);
			Func<int, int, bool> at = (x, y) => x >= 0 && y >= 0 && x < w && y < h && used[x, y];
			Dictionary<long, long> edges = new Dictionary<long, long>();
			Func<int, int, long> key = (x, y) => ((long)x << 32) | (uint)y;

			Expansion result = new Expansion();
			for(int x = 0; x < w; x++)
				for(int y = 0; y < h; y++)
				{
					if(!used[x, y]) continue;
					result.Area += Cell * Cell;
					int gx = x + minx;
					if(!at(x, y + 1)) edges.Add(key(gx, y + 1), key(gx + 1, y + 1));
					if(!at(x + 1, y)) edges.Add(key(gx + 1, y + 1), key(gx + 1, y));
					if(!at(x, y - 1) && y > 0) edges.Add(key(gx + 1, y), key(gx, y));
					if(!at(x - 1, y)) edges.Add(key(gx, y), key(gx, y + 1));
				}

			Func<long, Pt> world = k => origin + u * ((int)(k >> 32) * Cell) + v * ((int)(uint)k * Cell);
			result.OpeningStart = origin;
			result.OpeningEnd = origin + u * (opening * Cell);

			// The outer loop runs from the start of the opening round to its end
			List<long> starts = new List<long> { key(0, 0) };
			while(edges.Count > 0)
			{
				long start = starts.Count > 0 ? starts[0] : 0;
				if(starts.Count == 0) foreach(long k in edges.Keys) { start = k; break; }
				bool open = starts.Count > 0;
				starts.Clear();

				List<long> walk = new List<long> { start };
				long current = start, next;
				while(edges.TryGetValue(current, out next))
				{
					edges.Remove(current);
					walk.Add(next);
					current = next;
				}
				if(!open) walk.RemoveAt(walk.Count - 1); // closed: the last point repeats the first

				// Only the corners are needed
				List<Pt> loop = new List<Pt>();
				int n = walk.Count;
				for(int i = 0; i < n; i++)
				{
					bool end = open && (i == 0 || i == n - 1);
					if(!end && Math.Abs(Pt.Orient(world(walk[(i + n - 1) % n]), world(walk[i]), world(walk[(i + 1) % n]))) < 0.5) continue;
					loop.Add(world(walk[i]));
				}
				result.Loops.Add(loop);
			}
			return result;
		}
	}
}
