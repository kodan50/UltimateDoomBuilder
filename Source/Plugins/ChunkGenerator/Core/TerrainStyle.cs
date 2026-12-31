using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	internal static class TerrainStyle
	{
		private const int Step = 24;

		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			SectorSpec basespec = map.Palette[0];
			RoomLook look = rng.Pick(theme.Grounds);
			RoomLook alternate = rng.Pick(theme.Grounds);
			Liquid liquid = rng.Pick(theme.Liquids);
			map.SetSurround(look.Wall);

			bool sky = set.OpenSky || basespec.CeilingTexture == "F_SKY1";
			int levels = set.HeightVariation * 5 / 100;
			int skyheight = sky ? Math.Max(basespec.Ceiling, basespec.Floor + Step * levels + 192) : basespec.Ceiling;
			int highest = skyheight - 72;
			int up = Math.Max(0, Math.Min(levels, (highest - basespec.Floor) / Step));

			Noise hills = new Noise(rng.Next(int.MaxValue));
			Noise rocks = new Noise(rng.Next(int.MaxValue));
			Noise patches = new Noise(rng.Next(int.MaxValue));

			// Heights ramp up one step per cell away from the things that must stay flat
			int[] flat = map.Distance(i => map.Keep[i]);
			double pondlevel = -0.75 + set.Liquid * 0.0075;

			for(int i = 0; i < map.Count; i++)
			{
				map.Label[i] = Layout.Base;
				if(!map.Used[i] || map.Keep[i]) continue;

				Pt c = map.Center(i);
				double n = hills.Fractal(c.X / 420.0, c.Y / 420.0);
				int limit = Math.Max(0, flat[i] == int.MaxValue ? levels : flat[i] - 1);
				int level = (int)Math.Round(n * 1.6 * levels);
				level = Math.Max(-Math.Min(levels, limit), Math.Min(Math.Min(up, limit), level));
				int floor = basespec.Floor + level * Step;

				string ground = patches.Fractal(c.X / 300.0, c.Y / 300.0) > 0.18 ? alternate.Floor : look.Floor;
				SectorSpec spec = new SectorSpec
				{
					Floor = floor,
					Ceiling = sky ? skyheight : basespec.Ceiling,
					Light = sky ? Math.Max(basespec.Light, 176) : basespec.Light,
					FloorTexture = ground,
					CeilingTexture = sky ? "F_SKY1" : basespec.CeilingTexture,
					WallTexture = look.Wall, LowerTexture = look.Wall, UpperTexture = look.Wall
				};

				// Outcrops and boulders, too tall to climb
				double r = rocks.Fractal(c.X / 170.0, c.Y / 170.0);
				double edge = map.NearestKind[i] == EdgeKind.Wall && map.EdgeDist[i] < map.Cell * 1.5 ? 0.18 : 0.0;
				if(set.Density > 0 && limit >= 2 && r + edge > 0.75 - set.Density * 0.0075)
				{
					int rise = 64 + 32 * (int)((r + 1.0) * 2.0);
					spec.Floor = Math.Min(floor + rise, spec.Ceiling - (sky ? 40 : 0));
					spec.FloorTexture = look.Floor;
					spec.Special = 0;
					if(spec.Floor >= spec.Ceiling - 8) { map.Label[i] = Layout.Solid; continue; }
				}

				map.Label[i] = map.Add(spec);
			}

			if(set.Liquid > 0) Ponds(map, set, liquid, patches, flat);
			map.Connect();
		}

		// Shallow liquid in the hollows. The bed is one small step below the ground it replaces,
		// so anything that walks in can walk out again.
		private static void Ponds(Layout map, ChunkSettings set, Liquid liquid, Noise noise, int[] flat)
		{
			int basefloor = map.Palette[0].Floor;
			double threshold = -0.75 + set.Liquid * 0.0075;

			bool[] wet = new bool[map.Count];
			for(int i = 0; i < map.Count; i++)
			{
				if(!map.Used[i] || map.Keep[i] || flat[i] < 2 || map.Label[i] == Layout.Solid) continue;
				Pt c = map.Center(i);
				if(noise.Fractal(c.X / 340.0 + 31.7, c.Y / 340.0 - 12.3) < threshold)
					wet[i] = map.Palette[map.Label[i]].Floor <= basefloor; // never on high ground or outcrops
			}

			for(int i = 0; i < map.Count; i++)
			{
				if(!wet[i]) continue;

				// A puddle of one or two cells just looks like noise
				int neighbors = 0;
				for(int dir = 0; dir < 4; dir++)
				{
					int n = map.Neighbor(i, dir);
					if(n >= 0 && wet[n]) neighbors++;
				}
				if(neighbors < 2) continue;

				SectorSpec pond = map.Palette[map.Label[i]].Clone();
				pond.Floor -= 16;
				pond.FloorTexture = liquid.Flat;
				pond.Special = liquid.Special;
				map.Label[i] = map.Add(pond);
			}
		}
	}

	/// <summary>Smooth value noise in the range -1 to 1.</summary>
	internal class Noise
	{
		private readonly int seed;

		public Noise(int seed) { this.seed = seed; }

		private double Lattice(int x, int y)
		{
			unchecked
			{
				uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
				h = (h ^ (h >> 13)) * 1274126177u;
				return ((h ^ (h >> 16)) & 0xFFFF) / 32767.5 - 1.0;
			}
		}

		private double Smooth(double x, double y)
		{
			int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
			double fx = x - ix, fy = y - iy;
			fx = fx * fx * (3 - 2 * fx);
			fy = fy * fy * (3 - 2 * fy);
			double a = Lattice(ix, iy), b = Lattice(ix + 1, iy), c = Lattice(ix, iy + 1), d = Lattice(ix + 1, iy + 1);
			return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
		}

		public double Fractal(double x, double y)
		{
			return Smooth(x, y) * 0.67 + Smooth(x * 2.13 + 5.2, y * 2.13 + 1.3) * 0.33;
		}
	}
}
