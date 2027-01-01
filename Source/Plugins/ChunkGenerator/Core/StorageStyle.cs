using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// A warehouse: jagged piles of crates on a 64 unit grid with narrow aisles between them, and
	/// loose boxes in the open. The proportions follow the crate halls of the first Doom games.
	/// The sector keeps its own floor, ceiling and walls.
	/// </summary>
	internal static class StorageStyle
	{
		// Side texture and top flat
		private static readonly string[][] Big = { new[] { "CRATE1", "CRATOP2" }, new[] { "CRATE2", "CRATOP1" }, new[] { "CRATWIDE", "CRATOP1" } };
		private static readonly string[][] Small = { new[] { "CRATELIT", "CRATOP1" }, new[] { "CRATINY", "CRATOP1" } };

		private class Block
		{
			public int X, Y; // first cell of a 2 by 2 square on the map's 64 unit grid
			public Block(int x, int y) { X = x; Y = y; }
		}

		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			for(int i = 0; i < map.Count; i++) map.Label[i] = Layout.Base;

			SectorSpec room = map.Palette[0];
			int headroom = room.Ceiling - room.Floor;
			map.SetSurround(room.WallTexture);

			bool[] taken = new bool[map.Count];
			Piles(map, set, headroom, taken, rng);
			Loose(map, set, headroom, taken, rng);
			map.Connect();
		}

		private static SectorSpec Crate(Layout map, int height, string[] look)
		{
			SectorSpec spec = map.Palette[0].Clone();
			spec.Floor += height;
			spec.FloorTexture = look[1];
			spec.LowerTexture = look[0];
			spec.NoThings = true;
			return spec;
		}

		private static void Piles(Layout map, ChunkSettings set, int headroom, bool[] taken, Rng rng)
		{
			// Squares that lie wholly inside the room and clear of the doorways
			int startx = ((-(int)Math.Round(map.OriginX / map.Cell)) % 2 + 2) % 2, starty = ((-(int)Math.Round(map.OriginY / map.Cell)) % 2 + 2) % 2;
			Dictionary<int, Block> open = new Dictionary<int, Block>();
			List<int> keys = new List<int>();
			for(int y = starty; y + 1 < map.H; y += 2)
			{
				for(int x = startx; x + 1 < map.W; x += 2)
				{
					if(!Free(map, x, y) || !Free(map, x + 1, y) || !Free(map, x, y + 1) || !Free(map, x + 1, y + 1)) continue;
					int key = y * map.W + x;
					open[key] = new Block(x, y);
					keys.Add(key);
				}
			}

			int wanted = keys.Count * set.Density / 160, placed = 0;
			Dictionary<int, int> pile = new Dictionary<int, int>(); // square to pile number

			for(int number = 1; number <= 400 && placed < wanted && keys.Count > 0; number++)
			{
				int seed = keys[rng.Next(keys.Count)];
				if(pile.ContainsKey(seed) || Touches(map, pile, seed, number)) continue;

				string[] look = rng.Pick(Big);
				int size = rng.Range(1, 9);
				List<int> mine = new List<int> { seed };
				pile[seed] = number;

				// Grow a square at a time, which gives the stepped outline
				for(int attempt = 0; attempt < 40 && mine.Count < size; attempt++)
				{
					Block from = open[mine[rng.Next(mine.Count)]];
					int dir = rng.Next(4);
					int key = (from.Y + (dir == 1 ? 2 : (dir == 3 ? -2 : 0))) * map.W + from.X + (dir == 0 ? 2 : (dir == 2 ? -2 : 0));
					if(!open.ContainsKey(key) || pile.ContainsKey(key) || Touches(map, pile, key, number)) continue;
					pile[key] = number;
					mine.Add(key);
				}

				foreach(int key in mine)
				{
					// Most of a pile reaches the top; the rest is one crate high
					bool tall = rng.Chance(35 + set.HeightVariation / 2);
					int height = Math.Min(headroom, tall ? 128 : 64);
					int label = map.Add(Crate(map, height, look));
					Block b = open[key];
					for(int dy = 0; dy < 2; dy++)
					{
						for(int dx = 0; dx < 2; dx++)
						{
							int i = (b.Y + dy) * map.W + b.X + dx;
							map.Label[i] = label;
							taken[i] = true;
						}
					}
					placed++;
				}
			}
		}

		private static bool Free(Layout map, int x, int y)
		{
			if(x < 0 || y < 0 || x >= map.W || y >= map.H) return false;
			int i = y * map.W + x;
			return map.Inside[i] && !map.Keep[i];
		}

		// True when another pile is closer than an aisle's width
		private static bool Touches(Layout map, Dictionary<int, int> pile, int key, int number)
		{
			int x = key % map.W, y = key / map.W;
			for(int dy = -2; dy <= 2; dy += 2)
			{
				for(int dx = -2; dx <= 2; dx += 2)
				{
					int other;
					if(pile.TryGetValue((y + dy) * map.W + x + dx, out other) && other != number) return true;
				}
			}
			return false;
		}

		// Single boxes with room to walk all round them
		private static void Loose(Layout map, ChunkSettings set, int headroom, bool[] taken, Rng rng)
		{
			int cells = 0;
			for(int i = 0; i < map.Count; i++) if(map.Inside[i] && !map.Keep[i] && !taken[i]) cells++;
			int wanted = cells * set.Liquid / 1500;

			for(int attempt = 0; attempt < 600 && wanted > 0; attempt++)
			{
				bool large = rng.Chance(35);
				int size = large ? 2 : 1;
				int x = rng.Next(map.W), y = rng.Next(map.H);

				bool clear = true;
				for(int dy = -1; dy <= size; dy++)
				{
					for(int dx = -1; dx <= size; dx++)
					{
						bool within = dx >= 0 && dx < size && dy >= 0 && dy < size;
						int cx = x + dx, cy = y + dy;
						if(cx < 0 || cy < 0 || cx >= map.W || cy >= map.H) { if(within) clear = false; continue; }
						if(taken[cy * map.W + cx] || (within && !Free(map, cx, cy))) clear = false;
					}
				}
				if(!clear) continue;

				int height = large ? 64 : (rng.Chance(50) ? 32 : 16);
				string[] look = large ? rng.Pick(Big) : rng.Pick(Small);
				int label = map.Add(Crate(map, Math.Min(headroom, height), look));
				for(int dy = 0; dy < size; dy++)
				{
					for(int dx = 0; dx < size; dx++)
					{
						int i = (y + dy) * map.W + x + dx;
						map.Label[i] = label;
						taken[i] = true;
					}
				}

				// A smaller box on top of a large one
				if(large && rng.Chance(set.HeightVariation) && headroom >= 96)
				{
					int top = map.Add(Crate(map, 96, rng.Pick(Small)));
					map.Label[(y + rng.Next(2)) * map.W + x + rng.Next(2)] = top;
				}
				wanted--;
			}
		}
	}
}
