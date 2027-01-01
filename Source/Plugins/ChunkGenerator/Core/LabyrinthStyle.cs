using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// A maze of 128 unit passages between 64 unit walls, with some of its dead ends opened into
	/// loops, and tall chambers here and there that stand above the water when the maze is flooded.
	/// </summary>
	internal static class LabyrinthStyle
	{
		private const int Passage = 4, Wall = 2, Pitch = Passage + Wall; // in 32 unit cells
		private const int Rise = 96;                                     // how much taller a chamber is

		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			SectorSpec room = map.Palette[0];
			RoomLook look = theme.Rooms[rng.Next(theme.Rooms.Length)];
			map.SetSurround(look.Wall);

			for(int i = 0; i < map.Count; i++)
				map.Label[i] = map.Inside[i] && !map.Keep[i] ? Layout.Solid : Layout.Base;

			// Try the four corners of the grid and keep whichever fits the most junctions
			int shiftx = 0, shifty = 0, most = -1;
			for(int sy = 0; sy < Pitch; sy++)
			{
				for(int sx = 0; sx < Pitch; sx++)
				{
					int count = 0;
					for(int y = sy; y + Passage <= map.H; y += Pitch)
						for(int x = sx; x + Passage <= map.W; x += Pitch)
							if(Within(map, x, y, Passage, Passage)) count++;
					if(count > most) { most = count; shiftx = sx; shifty = sy; }
				}
			}

			int w = Math.Max(0, (map.W - shiftx - Passage) / Pitch + 1), h = Math.Max(0, (map.H - shifty - Passage) / Pitch + 1);
			bool[] junction = new bool[w * h];
			for(int n = 0; n < w * h; n++)
				junction[n] = Within(map, shiftx + n % w * Pitch, shifty + n / w * Pitch, Passage, Passage);

			// Links to the east (bit 1) and north (bit 2) of each junction
			int[] open = new int[w * h];
			Func<int, int, bool> possible = (n, dir) =>
			{
				int x = n % w, y = n / w;
				if(dir == 0) return x + 1 < w && junction[n] && junction[n + 1] && Within(map, shiftx + x * Pitch + Passage, shifty + y * Pitch, Wall, Passage);
				return y + 1 < h && junction[n] && junction[n + w] && Within(map, shiftx + x * Pitch, shifty + y * Pitch + Passage, Passage, Wall);
			};

			// Depth first, which makes long winding ways
			bool[] seen = new bool[w * h];
			for(int first = 0; first < w * h; first++)
			{
				if(!junction[first] || seen[first]) continue;
				seen[first] = true;
				Stack<int> path = new Stack<int>();
				path.Push(first);
				while(path.Count > 0)
				{
					int n = path.Peek();
					List<int[]> ways = new List<int[]>(); // neighbour, junction that holds the link, direction
					if(possible(n, 0) && !seen[n + 1]) ways.Add(new[] { n + 1, n, 0 });
					if(possible(n, 1) && !seen[n + w]) ways.Add(new[] { n + w, n, 1 });
					if(n % w > 0 && possible(n - 1, 0) && !seen[n - 1]) ways.Add(new[] { n - 1, n - 1, 0 });
					if(n >= w && possible(n - w, 1) && !seen[n - w]) ways.Add(new[] { n - w, n - w, 1 });
					if(ways.Count == 0) { path.Pop(); continue; }

					int[] way = ways[rng.Next(ways.Count)];
					open[way[1]] |= 1 << way[2];
					seen[way[0]] = true;
					path.Push(way[0]);
				}
			}

			// A low "maze" setting opens extra links, so that there are more ways round
			for(int n = 0; n < w * h; n++)
				for(int dir = 0; dir < 2; dir++)
					if(possible(n, dir) && (open[n] & (1 << dir)) == 0 && rng.Chance((100 - set.Density) / 3)) open[n] |= 1 << dir;

			for(int n = 0; n < w * h; n++)
			{
				if(!junction[n]) continue;
				int x = shiftx + n % w * Pitch, y = shifty + n / w * Pitch;

				SectorSpec spec = room.Clone();
				spec.FloorTexture = look.Floor;
				spec.CeilingTexture = set.OpenSky ? "F_SKY1" : look.Ceiling;
				spec.LowerTexture = spec.UpperTexture = spec.WallTexture = look.Wall;
				spec.Floor = room.Floor - 24 * rng.Range(0, 1 + set.HeightVariation / 34);
				spec.Light = Math.Max(96, room.Light - 16 * rng.Next(4));

				if(rng.Chance(8 + set.Liquid / 4))
				{
					spec.Ceiling = room.Ceiling + Rise;
					spec.CeilingTexture = set.OpenSky ? "F_SKY1" : theme.LightFlats[rng.Next(theme.LightFlats.Length)];
					spec.Light = 224;
					spec.AirPocket = true;
				}

				int label = map.Add(spec);
				Fill(map, x, y, Passage, Passage, label);

				SectorSpec link = spec.Clone();
				link.Ceiling = room.Ceiling;
				link.CeilingTexture = set.OpenSky ? "F_SKY1" : look.Ceiling;
				link.AirPocket = false;
				link.Light = Math.Max(96, room.Light - 48);
				if((open[n] & 1) != 0) Fill(map, x + Passage, y, Wall, Passage, map.Add(link));
				if((open[n] & 2) != 0) Fill(map, x, y + Passage, Passage, Wall, map.Add(link));
			}

			map.Connect();
		}

		private static bool Within(Layout map, int x, int y, int width, int height)
		{
			for(int dy = 0; dy < height; dy++)
				for(int dx = 0; dx < width; dx++)
					if(x + dx >= map.W || y + dy >= map.H || !map.Inside[(y + dy) * map.W + x + dx]) return false;
			return true;
		}

		private static void Fill(Layout map, int x, int y, int width, int height, int label)
		{
			for(int dy = 0; dy < height; dy++)
			{
				for(int dx = 0; dx < width; dx++)
				{
					int i = (y + dy) * map.W + x + dx;
					if(!map.Keep[i]) map.Label[i] = label;
				}
			}
		}
	}
}
