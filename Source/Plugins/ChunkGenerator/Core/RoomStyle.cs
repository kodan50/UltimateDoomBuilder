using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Cuts the region into rooms with walls and doorways, then dresses each room with a
	/// feature in the manner of OBLIGE's floor sinks, ceiling lights, pillars and crates.
	/// </summary>
	internal static class RoomStyle
	{
		private class Box
		{
			public int X1, Y1, X2, Y2; // inclusive cell range
			public int W { get { return X2 - X1 + 1; } }
			public int H { get { return Y2 - Y1 + 1; } }
			public Box(int x1, int y1, int x2, int y2) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; }
		}

		private class Cut
		{
			public List<int> Cells = new List<int>(); // the wall, in order
			public bool Vertical;
		}

		private enum Feature { Plain, Platform, Pool, Light, Pillars, Crates, Sunken, Altar }

		public static void Generate(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			// Work on the part of the grid that lies inside the region
			int x1 = map.W, y1 = map.H, x2 = 0, y2 = 0;
			for(int i = 0; i < map.Count; i++)
			{
				if(!map.Inside[i]) continue;
				x1 = Math.Min(x1, i % map.W); x2 = Math.Max(x2, i % map.W);
				y1 = Math.Min(y1, i / map.W); y2 = Math.Max(y2, i / map.W);
			}
			if(x2 < x1) return;

			// Room size: denser settings give smaller rooms
			int minside = Math.Max(4, (384 - set.Density * 2) / map.Cell);
			List<Box> rooms = new List<Box>();
			List<Cut> cuts = new List<Cut>();
			Split(map, new Box(x1, y1, x2, y2), minside, rng, rooms, cuts);

			for(int i = 0; i < map.Count; i++) map.Label[i] = Layout.Base;

			RoomLook main = rng.Pick(theme.Rooms);
			map.SetSurround(main.Wall);
			List<SectorSpec> specs = new List<SectorSpec>();
			foreach(Box room in rooms)
			{
				SectorSpec spec = RoomSpec(map, set, room, rng.Chance(60) ? main : rng.Pick(theme.Rooms), rng);
				specs.Add(spec);
				int label = map.Add(spec);
				ForEach(map, room, i => map.Label[i] = map.Keep[i] ? Layout.Base : label);
			}

			foreach(Cut cut in cuts)
				foreach(int i in cut.Cells)
					if(!map.Keep[i]) map.Label[i] = Layout.Solid;

			foreach(Cut cut in cuts)
				Doorways(map, set, theme, cut, rng);

			for(int r = 0; r < rooms.Count; r++)
				Decorate(map, set, theme, rooms[r], specs[r], rng);

			map.Connect();
			map.FillPockets();
		}

		private static void Split(Layout map, Box box, int minside, Rng rng, List<Box> rooms, List<Cut> cuts)
		{
			bool canx = box.W >= minside * 2 + 1, cany = box.H >= minside * 2 + 1;
			bool big = box.W > minside * 3 || box.H > minside * 3;
			if((!canx && !cany) || (!big && rng.Chance(30)))
			{
				rooms.Add(box);
				return;
			}

			bool vertical = canx && (!cany || box.W > box.H || (box.W == box.H && rng.Chance(50)));
			Cut cut = new Cut { Vertical = vertical };
			if(vertical)
			{
				int x = rng.Range(box.X1 + minside, box.X2 - minside);
				for(int y = box.Y1; y <= box.Y2; y++) cut.Cells.Add(y * map.W + x);
				cuts.Add(cut);
				Split(map, new Box(box.X1, box.Y1, x - 1, box.Y2), minside, rng, rooms, cuts);
				Split(map, new Box(x + 1, box.Y1, box.X2, box.Y2), minside, rng, rooms, cuts);
			}
			else
			{
				int y = rng.Range(box.Y1 + minside, box.Y2 - minside);
				for(int x = box.X1; x <= box.X2; x++) cut.Cells.Add(y * map.W + x);
				cuts.Add(cut);
				Split(map, new Box(box.X1, box.Y1, box.X2, y - 1), minside, rng, rooms, cuts);
				Split(map, new Box(box.X1, y + 1, box.X2, box.Y2), minside, rng, rooms, cuts);
			}
		}

		private static void ForEach(Layout map, Box box, Action<int> action)
		{
			for(int y = box.Y1; y <= box.Y2; y++)
				for(int x = box.X1; x <= box.X2; x++)
					action(y * map.W + x);
		}

		private static SectorSpec RoomSpec(Layout map, ChunkSettings set, Box room, RoomLook look, Rng rng)
		{
			SectorSpec basespec = map.Palette[0];
			int headroom = Math.Max(112, basespec.Ceiling - basespec.Floor);
			int rise = set.HeightVariation >= 25 ? rng.Range(0, set.HeightVariation >= 60 ? 3 : 2) * 8 : 0;

			// Big rooms tend to be tall and small ones low, but chance has a say, and now and then
			// a room goes the other way. The height variation setting decides how far it all goes.
			double size = Math.Sqrt(room.W * room.H) * map.Cell;
			double bysize = Math.Max(-1.0, Math.Min(1.0, (size - 512) / 384));
			if(rng.Chance(15)) bysize = -bysize;
			double swing = 0.5 * bysize + 0.4 * (rng.Range(-4, 4) / 4.0);
			int extra = (int)(Math.Max(headroom, 192) * swing * set.HeightVariation / 100);
			int floor = basespec.Floor + rise;
			return new SectorSpec
			{
				Floor = floor,
				Ceiling = floor + Math.Max(112, headroom + extra / 8 * 8),
				Light = Math.Max(112, Math.Min(224, basespec.Light + rng.Range(-2, 2) * 16)),
				FloorTexture = look.Floor,
				CeilingTexture = set.OpenSky && rng.Chance(25) ? "F_SKY1" : look.Ceiling,
				WallTexture = look.Wall, LowerTexture = look.Wall, UpperTexture = look.Wall
			};
		}

		// Open a way through every stretch of wall that separates two parts of the region
		private static void Doorways(Layout map, ChunkSettings set, Theme theme, Cut cut, Rng rng)
		{
			int across = cut.Vertical ? 1 : map.W;
			Func<int, bool> usable = i => map.Inside[i] && i - across >= 0 && i + across < map.Count &&
				map.Inside[i - across] && map.Inside[i + across] &&
				map.Label[i - across] != Layout.Solid && map.Label[i + across] != Layout.Solid;

			int width = Math.Max(2, 128 / map.Cell);
			int start = 0;
			while(start < cut.Cells.Count)
			{
				if(!usable(cut.Cells[start])) { start++; continue; }
				int end = start;
				while(end + 1 < cut.Cells.Count && usable(cut.Cells[end + 1])) end++;

				int length = end - start + 1;
				if(length >= 2)
				{
					int w = Math.Min(width, length);
					int at = length > w + 1 ? rng.Range(start + 1, end - w) : start;
					Doorway(map, set, theme, cut, at, w, width, rng);
				}
				start = end + 1;
			}
		}

		private static void Doorway(Layout map, ChunkSettings set, Theme theme, Cut cut, int at, int w, int fullwidth, Rng rng)
		{
			int across = cut.Vertical ? 1 : map.W;
			int floor = int.MinValue, ceiling = int.MaxValue;
			bool clean = true;
			for(int k = at; k < at + w; k++)
			{
				int i = cut.Cells[k];
				SectorSpec a = map.Palette[map.Label[i - across]], b = map.Palette[map.Label[i + across]];
				floor = Math.Max(floor, Math.Max(a.Floor, b.Floor));
				ceiling = Math.Min(ceiling, Math.Min(a.Ceiling, b.Ceiling));
				if(map.Keep[i] || map.Keep[i - across] || map.Keep[i + across]) clean = false;
			}

			// A real door needs solid jambs at both ends and clear floor on both faces
			bool jambs = at > 0 && at + w < cut.Cells.Count &&
				map.Label[cut.Cells[at - 1]] == Layout.Solid && map.Label[cut.Cells[at + w]] == Layout.Solid &&
				map.EdgeDist[cut.Cells[at - 1]] >= map.Cell && map.EdgeDist[cut.Cells[at + w]] >= map.Cell;

			string door = null;
			int label;
			SectorSpec near = map.Palette[map.Label[cut.Cells[at] - across]];
			if(set.Doors && clean && jambs && w == fullwidth && ceiling - floor >= 72 && rng.Chance(55))
			{
				door = rng.Pick(theme.Doors);
				label = map.Add(new SectorSpec
				{
					Floor = floor, Ceiling = floor, Light = near.Light,
					FloorTexture = "FLOOR4_8", CeilingTexture = "FLAT20",
					WallTexture = "DOORTRAK", LowerTexture = near.WallTexture,
					UpperTexture = door, IsDoor = true
				});
			}
			else
			{
				SectorSpec arch = near.Clone();
				arch.Floor = floor;
				arch.Ceiling = Math.Max(floor + 72, Math.Min(ceiling, floor + 128));
				label = map.Add(arch);
			}

			for(int k = at; k < at + w; k++)
				if(!map.Keep[cut.Cells[k]]) map.Label[cut.Cells[k]] = label;

			// A tall room gets a lintel in front of the door, so the door is only as high as its picture
			if(door == null) return;
			int top = Math.Min(ceiling, floor + DoorHeight(door));
			foreach(int side in new[] { -across, across })
			{
				SectorSpec beside = map.Palette[map.Label[cut.Cells[at] + side]];
				if(beside.Ceiling <= top) continue;
				SectorSpec frame = beside.Clone();
				frame.Floor = floor;
				frame.Ceiling = top;
				frame.CeilingTexture = "FLAT20";
				int framed = map.Add(frame);
				for(int k = at; k < at + w; k++) map.Label[cut.Cells[k] + side] = framed;
			}
		}

		/// <summary>The height of a stock door texture.</summary>
		internal static int DoorHeight(string texture)
		{
			switch(texture)
			{
				case "BIGDOOR1": return 96;
				case "BIGDOOR6": return 112;
				case "DOOR1":
				case "DOOR3": return 72;
				default: return 128;
			}
		}

		private static void Decorate(Layout map, ChunkSettings set, Theme theme, Box room, SectorSpec spec, Rng rng)
		{
			// Features sit well inside the room, leaving a walkway all round
			int margin = Math.Max(2, 96 / map.Cell);
			Box inner = new Box(room.X1 + margin, room.Y1 + margin, room.X2 - margin, room.Y2 - margin);
			if(inner.W < 2 || inner.H < 2) return;

			bool clear = true;
			ForEach(map, inner, i => { if(map.Keep[i] || !map.Inside[i] || map.EdgeDist[i] < map.Cell) clear = false; });
			if(!clear) return;

			Feature[] choices = { Feature.Plain, Feature.Platform, Feature.Pool, Feature.Light, Feature.Pillars, Feature.Crates, Feature.Sunken };
			// Only themes with altars roll for them, so that other themes keep their layouts
			Feature feature = theme.Altars && inner.W >= 4 && inner.H >= 4 && rng.Chance(25) ? Feature.Altar : rng.Pick(choices);
			if(feature == Feature.Pool && set.Liquid == 0) feature = Feature.Light;

			SectorSpec s = spec.Clone();
			switch(feature)
			{
				case Feature.Altar:
					Altar(map, set, theme, room, inner, spec, rng);
					break;

				case Feature.Platform:
					s.Floor += 24;
					s.Ceiling = Math.Max(s.Ceiling, s.Floor + 96);
					s.FloorTexture = rng.Pick(theme.Rooms).Floor;
					s.LowerTexture = rng.Pick(theme.Steps);
					Fill(map, inner, s);
					break;

				case Feature.Sunken:
					s.Floor -= 24;
					s.LowerTexture = rng.Pick(theme.Steps);
					Fill(map, inner, s);
					break;

				case Feature.Pool:
					Liquid liquid = rng.Pick(theme.Liquids);
					s.Floor -= 16;
					s.FloorTexture = liquid.Flat;
					s.Special = liquid.Special;
					Fill(map, inner, s);
					break;

				case Feature.Light:
					s.Ceiling += 16;
					s.CeilingTexture = rng.Pick(theme.LightFlats);
					s.Light = Math.Min(255, s.Light + 48);
					Fill(map, inner, s);
					break;

				case Feature.Pillars:
				{
					int size = Math.Max(1, 64 / map.Cell);
					int[] xs = { inner.X1, inner.X2 - size + 1 }, ys = { inner.Y1, inner.Y2 - size + 1 };
					if(inner.W <= size * 2 || inner.H <= size * 2) break;
					foreach(int x in xs)
						foreach(int y in ys)
							ForEach(map, new Box(x, y, x + size - 1, y + size - 1), i => map.Label[i] = Layout.Solid);
					break;
				}

				case Feature.Crates:
				{
					int size = Math.Max(1, 64 / map.Cell);
					int count = rng.Range(2, 5);
					int pick = rng.Next(theme.Crates.Length / 2) * 2;
					for(int n = 0; n < count; n++)
					{
						if(inner.W < size || inner.H < size) break;
						int x = rng.Range(inner.X1, inner.X2 - size + 1), y = rng.Range(inner.Y1, inner.Y2 - size + 1);
						SectorSpec crate = spec.Clone();
						crate.Floor += 64;
						crate.FloorTexture = theme.Crates[pick + 1];
						crate.LowerTexture = theme.Crates[pick];
						if(crate.Ceiling - crate.Floor < 16) break;
						Fill(map, new Box(x, y, x + size - 1, y + size - 1), crate);
					}
					break;
				}
			}
		}

		// A dais of two steps, in a shallow moat when there is liquid to fill it. Every rise is a
		// step that can be walked up.
		private static void Altar(Layout map, ChunkSettings set, Theme theme, Box room, Box inner, SectorSpec spec, Rng rng)
		{
			string trim = rng.Pick(theme.Steps);
			bool moat = rng.Chance(set.Liquid * 2);
			if(moat)
			{
				Box ring = new Box(inner.X1 - 1, inner.Y1 - 1, inner.X2 + 1, inner.Y2 + 1);
				bool clear = true;
				ForEach(map, ring, i => { if(map.Keep[i] || !map.Inside[i]) clear = false; });
				if(clear)
				{
					Liquid liquid = rng.Pick(theme.Liquids);
					SectorSpec pool = spec.Clone();
					pool.Floor -= 16;
					pool.FloorTexture = liquid.Flat;
					pool.Special = liquid.Special;
					pool.LowerTexture = trim;
					Fill(map, ring, pool);
				}
				else moat = false;
			}

			SectorSpec low = spec.Clone();
			low.Floor += moat ? 8 : 24;
			low.Ceiling = Math.Max(low.Ceiling, low.Floor + 128);
			low.LowerTexture = trim;
			low.FloorTexture = rng.Pick(theme.Rooms).Floor;
			Fill(map, inner, low);

			SectorSpec top = low.Clone();
			top.Floor += 24;
			top.Ceiling = Math.Max(top.Ceiling, top.Floor + 128);
			top.CeilingTexture = rng.Pick(theme.LightFlats);
			top.Light = Math.Min(255, top.Light + 48);
			top.Centerpiece = rng.Chance(50) ? 41 : 35; // evil eye or candelabra
			Fill(map, new Box(inner.X1 + 1, inner.Y1 + 1, inner.X2 - 1, inner.Y2 - 1), top);
		}

		private static void Fill(Layout map, Box box, SectorSpec spec)
		{
			int label = map.Add(spec);
			ForEach(map, box, i => map.Label[i] = label);
		}
	}
}
