using System;
using System.Collections.Generic;

// The cellular automaton follows GRID_CLASS.generate_cave in OBLIGE 7.70
// (scripts/automata.lua) by Andrew Apted, GPL version 2 or later.

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	internal static class CaveStyle
	{
		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			RoomLook look = rng.Pick(theme.Caves);
			map.SetSurround(look.Wall);
			bool[] solid = Automaton(map, set, rng);

			for(int i = 0; i < map.Count; i++)
				map.Label[i] = solid[i] ? Layout.Solid : Layout.Base;

			AssignHeights(map, set, theme, look, rng);
			map.Connect();
			map.FillPockets();
		}

		private static bool[] Automaton(Layout map, ChunkSettings set, Rng rng)
		{
			int w = map.W, h = map.H;
			int[] work = new int[map.Count], temp = new int[map.Count];
			bool[] fixedopen = new bool[map.Count];
			int chance = 18 + set.Density * 36 / 100;

			for(int i = 0; i < map.Count; i++)
			{
				if(map.Keep[i]) { fixedopen[i] = true; continue; }
				if(!map.Inside[i])
				{
					// beyond a plain wall counts as rock, so the cave hugs it
					work[i] = map.NearestKind[i] == EdgeKind.Wall ? 1 : 0;
					continue;
				}
				bool hugging = map.NearestKind[i] == EdgeKind.Wall && map.EdgeDist[i] < map.Cell;
				work[i] = rng.Chance(hugging ? chance + 14 : chance) ? 1 : 0;
			}

			for(int loop = 1; loop <= 7; loop++)
			{
				for(int y = 0; y < h; y++)
				{
					for(int x = 0; x < w; x++)
					{
						int i = y * w + x;
						if(fixedopen[i]) { temp[i] = 0; continue; }
						if(!map.Inside[i] || x == 0 || x == w - 1 || y == 0 || y == h - 1) { temp[i] = work[i]; continue; }

						int near = 0;
						for(int dy = -1; dy <= 1; dy++)
							for(int dx = -1; dx <= 1; dx++)
								near += work[i + dy * w + dx];

						if(near >= 5) { temp[i] = 1; continue; }
						if(loop >= 5 || x < 2 || x >= w - 2 || y < 2 || y >= h - 2) { temp[i] = 0; continue; }

						int wide = 0;
						for(int dy = -2; dy <= 2; dy++)
							for(int dx = -2; dx <= 2; dx++)
								if(!(Math.Abs(dx) == 2 && Math.Abs(dy) == 2))
									wide += work[i + dy * w + dx];

						temp[i] = wide <= 2 ? 1 : 0;
					}
				}
				int[] swap = work; work = temp; temp = swap;
			}

			bool[] result = new bool[map.Count];
			for(int i = 0; i < map.Count; i++) result[i] = work[i] != 0 && !fixedopen[i];
			return result;
		}

		// Split the open floor into patches, then give neighbouring patches gently differing heights
		private static void AssignHeights(Layout map, ChunkSettings set, Theme theme, RoomLook look, Rng rng)
		{
			int[] zone = new int[map.Count];
			for(int i = 0; i < map.Count; i++) zone[i] = -1;

			List<int> open = new List<int>();
			for(int i = 0; i < map.Count; i++)
				if(map.Used[i] && map.Label[i] != Layout.Solid && !map.Keep[i]) open.Add(i);

			// Zone 0 is the untouched floor around the doorways
			List<List<int>> frontier = new List<List<int>> { new List<int>() };
			for(int i = 0; i < map.Count; i++)
				if(map.Keep[i] && map.Used[i]) { zone[i] = 0; frontier[0].Add(i); }

			int patches = Math.Max(1, open.Count / 28);
			for(int p = 0; p < patches && open.Count > 0; p++)
			{
				int i = open[rng.Next(open.Count)];
				if(zone[i] >= 0) continue;
				zone[i] = frontier.Count;
				frontier.Add(new List<int> { i });
			}

			bool grew = true;
			while(grew)
			{
				grew = false;
				for(int z = 0; z < frontier.Count; z++)
				{
					List<int> next = new List<int>();
					foreach(int i in frontier[z])
					{
						for(int dir = 0; dir < 4; dir++)
						{
							if(!map.Linked(i, dir)) continue;
							int n = map.Neighbor(i, dir);
							if(!map.Used[n] || zone[n] >= 0 || map.Label[n] == Layout.Solid) continue;
							if(rng.Chance(30)) { next.Add(i); continue; } // ragged borders
							zone[n] = z;
							next.Add(n);
							grew = true;
						}
					}
					if(next.Count > 0) grew = true;
					frontier[z] = next;
				}
			}

			// Which patches touch which
			HashSet<int>[] adjacent = new HashSet<int>[frontier.Count];
			for(int z = 0; z < adjacent.Length; z++) adjacent[z] = new HashSet<int>();
			for(int i = 0; i < map.Count; i++)
			{
				if(zone[i] < 0) continue;
				for(int dir = 0; dir < 2; dir++)
				{
					int n = map.Neighbor(i, dir);
					if(n >= 0 && zone[n] >= 0 && zone[n] != zone[i])
					{
						adjacent[zone[i]].Add(zone[n]);
						adjacent[zone[n]].Add(zone[i]);
					}
				}
			}

			SectorSpec basespec = map.Palette[0];
			int headroom = Math.Max(96, basespec.Ceiling - basespec.Floor);
			int reach = set.HeightVariation * 4 / 100; // in steps of 8

			int[] floor = new int[frontier.Count];
			bool[] done = new bool[frontier.Count];
			floor[0] = basespec.Floor;
			done[0] = true;

			List<int> order = new List<int> { 0 };
			for(int k = 0; k < order.Count; k++)
			{
				foreach(int n in adjacent[order[k]])
				{
					if(done[n]) continue;
					int low = int.MinValue, high = int.MaxValue;
					foreach(int m in adjacent[n])
					{
						if(!done[m]) continue;
						low = Math.Max(low, floor[m] - Layout.MaxStep);
						high = Math.Min(high, floor[m] + Layout.MaxStep);
					}
					int want = floor[order[k]] + rng.Range(-Math.Min(3, reach), Math.Min(3, reach)) * 8;
					want = Math.Max(basespec.Floor - reach * 24, Math.Min(basespec.Floor + reach * 24, want));
					floor[n] = low <= high ? Math.Max(low, Math.Min(high, want)) : floor[order[k]];
					done[n] = true;
					order.Add(n);
				}
			}

			int[] label = new int[frontier.Count];
			for(int z = 1; z < frontier.Count; z++)
			{
				if(!done[z]) floor[z] = basespec.Floor;
				int extra = rng.Range(-1, 3) * 16 * set.HeightVariation / 100;
				label[z] = map.Add(new SectorSpec
				{
					Floor = floor[z],
					Ceiling = floor[z] + Math.Max(96, headroom + extra / 8 * 8),
					Light = Clamp(basespec.Light + rng.Range(-2, 1) * 16),
					FloorTexture = look.Floor,
					CeilingTexture = basespec.CeilingTexture == "F_SKY1" || set.OpenSky ? "F_SKY1" : look.Ceiling,
					WallTexture = look.Wall, LowerTexture = look.Wall, UpperTexture = look.Wall
				});
			}

			// The rock beside the doorways should look like the rest of the cave
			label[0] = Layout.Base;

			for(int i = 0; i < map.Count; i++)
				if(map.Label[i] != Layout.Solid && zone[i] >= 0) map.Label[i] = label[zone[i]];

			Pools(map, set, theme, zone, rng);
		}

		private static void Pools(Layout map, ChunkSettings set, Theme theme, int[] zone, Rng rng)
		{
			// Only cells well inside one patch, so the rim is never more than one step high
			List<int> candidates = new List<int>();
			for(int i = 0; i < map.Count; i++)
				if(Interior(map, zone, i)) candidates.Add(i);

			int want = candidates.Count * set.Liquid / 250;
			if(want < 3) return;
			Liquid liquid = rng.Pick(theme.Liquids);

			for(int tries = 0; tries < 40 && want > 0; tries++)
			{
				int start = candidates[rng.Next(candidates.Count)];
				if(!Interior(map, zone, start)) continue;

				SectorSpec pool = map.Palette[map.Label[start]].Clone();
				pool.Floor -= 16;
				pool.FloorTexture = liquid.Flat;
				pool.Special = liquid.Special;
				pool.Light = Clamp(pool.Light + 16);
				int label = map.Add(pool);

				List<int> blob = new List<int> { start };
				int size = rng.Range(3, 14);
				int oldlabel = map.Label[start];
				map.Label[start] = label;
				want--;

				for(int k = 0; k < blob.Count && blob.Count < size; k++)
				{
					for(int dir = 0; dir < 4 && blob.Count < size; dir++)
					{
						int n = map.Neighbor(blob[k], dir);
						if(n < 0 || zone[n] != zone[start] || map.Label[n] != oldlabel || !Interior(map, zone, n) || rng.Chance(25)) continue;
						map.Label[n] = label;
						blob.Add(n);
						want--;
					}
				}
			}
		}

		private static bool Interior(Layout map, int[] zone, int i)
		{
			if(!map.Inside[i] || map.Keep[i] || zone[i] <= 0 || map.Label[i] == Layout.Solid) return false;
			for(int dir = 0; dir < 4; dir++)
			{
				int n = map.Neighbor(i, dir);
				if(n < 0 || (map.Label[n] != Layout.Solid && zone[n] != zone[i])) return false;
			}
			return true;
		}

		private static int Clamp(int light) { return Math.Max(96, Math.Min(255, light)); }
	}
}
