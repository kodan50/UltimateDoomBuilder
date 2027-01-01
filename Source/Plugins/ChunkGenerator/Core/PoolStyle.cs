using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// A tiled hall of pools: a walkway round the walls, rounded basins that step down into
	/// water, pillars, and a raised ceiling with light openings over the water.
	/// </summary>
	internal static class PoolStyle
	{
		private const int Step = 24;

		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			SectorSpec deck = map.Palette[0];
			int[] fromwall = map.Distance(i => !map.Inside[i]);
			for(int i = 0; i < map.Count; i++) map.Label[i] = Layout.Base;

			// Which pool each cell belongs to, 0 for the walkway
			int[] pool = Pools(map, set, fromwall, rng);
			int[] fromedge = map.Distance(i => pool[i] == 0);

			List<string> basins = new List<string>();
			foreach(RoomLook look in theme.Caves) basins.Add(look.Floor);
			int levels = 1 + set.HeightVariation * 2 / 100;
			string light = theme.LightFlats[0];

			for(int i = 0; i < map.Count; i++)
			{
				if(pool[i] == 0 || map.Keep[i]) continue;

				string tile = basins[(pool[i] + set.Seed) % basins.Count];
				SectorSpec spec = deck.Clone();
				spec.Floor = deck.Floor - Step * Math.Min(levels, fromedge[i]);
				spec.FloorTexture = tile;
				spec.LowerTexture = tile;
				spec.Water = true;
				spec.WaterSurface = deck.Floor - 8;
				if(!set.SwimmableWater) spec.FloorTexture = theme.Liquids[0].Flat;

				// Over the middle of a pool the ceiling lifts, with squares of light or open sky
				if(fromedge[i] >= 2)
				{
					int x = i % map.W + (int)Math.Round(map.OriginX / map.Cell), y = i / map.W + (int)Math.Round(map.OriginY / map.Cell);
					spec.Ceiling = deck.Ceiling + 32;
					if((x & 3) < 2 && (y & 3) < 2)
					{
						spec.CeilingTexture = set.OpenSky ? "F_SKY1" : light;
						spec.Light = 232;
					}
				}
				map.Label[i] = map.Add(spec);
			}

			Pillars(map, set, fromwall, rng);
			map.Connect();
		}

		private static int[] Pools(Layout map, ChunkSettings set, int[] fromwall, Rng rng)
		{
			int[] pool = new int[map.Count];
			Func<int, bool> free = i => map.Inside[i] && !map.Keep[i] && fromwall[i] >= 3;

			int open = 0;
			for(int i = 0; i < map.Count; i++) if(free(i)) open++;
			if(set.Liquid == 0 || open < 12) return pool;

			int wanted = open * (30 + set.Liquid / 2) / 100, covered = 0, count = 0;
			for(int attempt = 0; attempt < 600 && covered < wanted; attempt++)
			{
				// Big pools are tried first, then whatever still fits
				int largest = Math.Max(4, 18 - attempt / 40);
				int w = rng.Range(3, largest), h = rng.Range(3, largest);
				int x0 = rng.Next(Math.Max(1, map.W - w)), y0 = rng.Next(Math.Max(1, map.H - h));
				if(x0 + w > map.W || y0 + h > map.H) continue;

				bool fits = true;
				for(int y = y0 - 2; y < y0 + h + 2 && fits; y++)
				{
					for(int x = x0 - 2; x < x0 + w + 2 && fits; x++)
					{
						bool within = x >= x0 && x < x0 + w && y >= y0 && y < y0 + h;
						if(x < 0 || y < 0 || x >= map.W || y >= map.H) { if(within) fits = false; continue; }
						int i = y * map.W + x;
						if(pool[i] != 0 || (within && !free(i))) fits = false;
					}
				}
				if(!fits) continue;

				count++;
				int round = Math.Min(w, h) >= 9 ? 3 : (Math.Min(w, h) >= 5 ? 2 : 0);
				for(int y = 0; y < h; y++)
				{
					for(int x = 0; x < w; x++)
					{
						// Cut the corners so that the basin reads as rounded
						if(Math.Min(x, w - 1 - x) + Math.Min(y, h - 1 - y) < round) continue;
						pool[(y0 + y) * map.W + x0 + x] = count;
						covered++;
					}
				}
			}
			return pool;
		}

		// Square columns of 64 on a regular grid, some of them standing in the water
		private static void Pillars(Layout map, ChunkSettings set, int[] fromwall, Rng rng)
		{
			if(set.Density <= 0) return;
			const int Spacing = 8;
			int shiftx = rng.Next(Spacing), shifty = rng.Next(Spacing);

			for(int y = 1; y + 2 < map.H; y++)
			{
				for(int x = 1; x + 2 < map.W; x++)
				{
					if((x + shiftx) % Spacing != 0 || (y + shifty) % Spacing != 0 || !rng.Chance(set.Density)) continue;

					bool clear = true;
					for(int dy = -1; dy <= 2; dy++)
					{
						for(int dx = -1; dx <= 2; dx++)
						{
							int i = (y + dy) * map.W + x + dx;
							if(!map.Inside[i] || map.Keep[i] || fromwall[i] < 3) clear = false;
						}
					}
					if(!clear) continue;

					for(int dy = 0; dy < 2; dy++)
						for(int dx = 0; dx < 2; dx++)
							map.Label[(y + dy) * map.W + x + dx] = Layout.Solid;
				}
			}
		}
	}
}
