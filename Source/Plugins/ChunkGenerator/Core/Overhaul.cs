using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Which texture replaces which. One set is shared by all the selected sectors, so that
	/// surfaces that matched before still match afterwards.
	/// </summary>
	public class TextureSwaps
	{
		public readonly Dictionary<string, string> Walls = new Dictionary<string, string>();
		public readonly Dictionary<string, string> Floors = new Dictionary<string, string>();
		public readonly Dictionary<string, string> Ceilings = new Dictionary<string, string>();

		public static string Apply(Dictionary<string, string> swaps, string texture)
		{
			string result;
			return texture != null && swaps.TryGetValue(texture, out result) ? result : texture;
		}
	}

	/// <summary>
	/// Works over sectors that already exist: their outline, heights and doorways stay, their
	/// textures are swapped for the theme's, and detail is added inside them as new sectors.
	/// </summary>
	public static class Overhaul
	{
		private const int Cell = 32;
		private const int MaxCells = 30000;

		public static TextureSwaps Swaps(IList<RegionInput> inputs, ChunkSettings set)
		{
			TextureSwaps swaps = new TextureSwaps();
			bool match = set.Theme == "Match sector";
			bool custom = set.CustomTextures != null && set.CustomTextures.Count > 0;
			if(!set.Retexture || inputs.Count == 0 || (match && !custom)) return swaps;

			Theme theme = Theme.Get(set, inputs[0]);

			// Most used first, so that the main texture gets the theme's main texture
			Dictionary<string, double> walls = new Dictionary<string, double>(), floors = new Dictionary<string, double>(), ceilings = new Dictionary<string, double>();
			foreach(RegionInput input in inputs)
			{
				foreach(KeyValuePair<string, double> w in input.WallLengths)
					if(!KeepWall(w.Key)) Count(walls, w.Key, w.Value);
				if(!KeepFlat(input.FloorTexture) && !input.KeepFloor) Count(floors, input.FloorTexture, Length(input));
				if(!KeepFlat(input.CeilingTexture)) Count(ceilings, input.CeilingTexture, Length(input));
			}

			// With "Match sector" only the surfaces that have a custom texture change
			if(!match || set.CustomTextures.ContainsKey(TextureSlot.Wall))
				Assign(swaps.Walls, walls, Array.ConvertAll(theme.Rooms, r => r.Wall));
			if(!match || set.CustomTextures.ContainsKey(TextureSlot.Floor) || set.CustomTextures.ContainsKey(TextureSlot.SecondFloor))
				Assign(swaps.Floors, floors, Array.ConvertAll(theme.Rooms, r => r.Floor));
			if(!match)
				Assign(swaps.Ceilings, ceilings, Array.ConvertAll(theme.Rooms, r => r.Ceiling));
			return swaps;
		}

		private static void Count(Dictionary<string, double> totals, string name, double amount)
		{
			double total;
			totals.TryGetValue(name, out total);
			totals[name] = total + amount;
		}

		private static double Length(RegionInput input)
		{
			double total = 0;
			foreach(RegionEdge e in input.Edges) total += Pt.Distance(e.A, e.B);
			return total;
		}

		private static void Assign(Dictionary<string, string> swaps, Dictionary<string, double> used, string[] choices)
		{
			List<string> distinct = new List<string>();
			foreach(string c in choices) if(!distinct.Contains(c)) distinct.Add(c);

			List<string> names = new List<string>(used.Keys);
			names.Sort((a, b) => used[a] != used[b] ? used[b].CompareTo(used[a]) : string.CompareOrdinal(a, b));
			for(int i = 0; i < names.Count; i++) swaps[names[i]] = distinct[i % distinct.Count];
		}

		// Doors, switches, liquids and the like mean something to the player, so they stay
		internal static bool KeepWall(string name)
		{
			return string.IsNullOrEmpty(name) || name == "-" || name.StartsWith("SW") || name.StartsWith("SKY") ||
				name.StartsWith("EXIT") || name.Contains("DOOR") || name.Contains("FALL") || name.StartsWith("FIRE");
		}

		private static bool KeepFlat(string name)
		{
			return string.IsNullOrEmpty(name) || name == "-" || name == "F_SKY1" || name.StartsWith("NUKAGE") ||
				name.StartsWith("FWATER") || name.StartsWith("LAVA") || name.StartsWith("BLOOD") || name.StartsWith("SLIME");
		}

		public static Plan Generate(RegionInput input, ChunkSettings settings, TextureSwaps swaps)
		{
			if(input.Edges.Count < 3) throw new InvalidOperationException("The sector does not have a closed outline.");

			ChunkSettings set = settings.Clone();
			set.Style = ChunkStyle.Rooms;
			set.OpenSky = false;
			set.NoBarrels = true;

			RegionInput looks = input.Retextured(swaps);
			Theme theme = Theme.Get(set, looks);

			if(input.RetextureOnly) return Untouched(looks, swaps);

			// Where detail would block a way through, try again with less of it
			for(int attempt = 0; attempt < 4; attempt++)
			{
				ChunkSettings eased = set.Clone();
				eased.Density = set.Density * (4 - attempt) / 4;
				if(attempt >= 2) { eased.Ribs = false; eased.Pillars = false; }

				Plan plan = Attempt(looks, eased, theme, unchecked(settings.Seed + attempt * 7919));
				plan.Swaps = swaps;
				plan.SeedUsed = settings.Seed;
				if(plan.Connected || !Generator.OutlineConnected(looks)) { plan.Connected = true; return plan; }
			}

			Plan bare = Untouched(looks, swaps);
			bare.Warnings.Add("Added detail would have blocked a way through, so only textures change in one sector.");
			return bare;
		}

		private static Plan Untouched(RegionInput looks, TextureSwaps swaps)
		{
			Plan plan = new Plan { Swaps = swaps };
			plan.Sectors.Add(new Layout(looks, CellSize(looks), 0).Palette[0]);
			return plan;
		}

		private static int CellSize(RegionInput input)
		{
			double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
			foreach(RegionEdge e in input.Edges)
			{
				minx = Math.Min(minx, e.A.X); maxx = Math.Max(maxx, e.A.X);
				miny = Math.Min(miny, e.A.Y); maxy = Math.Max(maxy, e.A.Y);
			}
			int cell = Cell;
			while((maxx - minx) * (maxy - miny) / ((double)cell * cell) > MaxCells) cell *= 2;
			return cell;
		}

		private static Plan Attempt(RegionInput input, ChunkSettings set, Theme theme, int seed)
		{
			Rng rng = new Rng(seed);
			Layout map = new Layout(input, CellSize(input), Math.Max(48, set.Clearance));
			Detail(map, set, theme, rng);
			map.Connect();

			MeshResult mesh = new Mesher(map).Build(0, false, rng);
			new Populator(map, mesh, set, theme, new Rng(seed ^ 0x5F3759DF)).Populate();
			return mesh.Plan;
		}

		private static void Detail(Layout map, ChunkSettings set, Theme theme, Rng rng)
		{
			SectorSpec basespec = map.Palette[0];
			int amount = set.Density;
			if(amount <= 0) return;

			bool sky = basespec.CeilingTexture == "F_SKY1";
			int headroom = basespec.Ceiling - basespec.Floor;

			// One choice of materials for the whole sector, so that the detail reads as a design
			RoomLook accent = rng.Pick(theme.Rooms);
			string trim = rng.Pick(theme.Steps);
			string light = rng.Pick(theme.LightFlats);
			Liquid liquid = rng.Pick(theme.Liquids);
			bool channel = rng.Chance(set.Liquid);
			int spacing = amount > 66 ? 4 : (amount > 33 ? 5 : 6);
			int rise = 8 + 8 * rng.Range(0, Math.Max(0, set.HeightVariation / 34 + 1));
			int shift = rng.Next(spacing);

			// Rings of cells counted inwards from the walls
			int[] ring = map.Distance(i => !map.Inside[i]);

			for(int i = 0; i < map.Count; i++)
			{
				map.Label[i] = Layout.Base;
				if(!map.Used[i] || map.Keep[i]) continue;

				int x = i % map.W, y = i / map.W;
				// Counted from the map's origin, so that neighbouring sectors line up
				int gx = x + (int)Math.Round(map.OriginX / map.Cell), gy = y + (int)Math.Round(map.OriginY / map.Cell);
				int r = ring[i];
				SectorSpec spec = basespec.Clone();

				if(r <= 1)
				{
					bool sidewall = Outside(map, x - 1, y) || Outside(map, x + 1, y);
					bool endwall = Outside(map, x, y - 1) || Outside(map, x, y + 1);
					int along = Mod((sidewall ? gy : gx) + shift, spacing);
					bool plainwall = map.NearestKind[i] == EdgeKind.Wall;

					if(set.Ribs && amount >= 25 && plainwall && map.Inside[i] && sidewall != endwall && along == 0 && Open(map, x, y, 3))
					{
						map.Label[i] = Layout.Solid;
						continue;
					}

					if(channel && plainwall && headroom >= 64)
					{
						spec.Floor -= 16;
						spec.FloorTexture = liquid.Flat;
						spec.Special = liquid.Special;
						spec.LowerTexture = trim;
					}
					else if(set.Border && headroom >= 72)
					{
						spec.Floor += 8;
						spec.FloorTexture = accent.Floor;
						spec.LowerTexture = trim;
					}

					// A lit panel half way between ribs
					if(set.CeilingDetail && !sky && plainwall && along == spacing / 2)
					{
						spec.CeilingTexture = light;
						spec.Light = Math.Min(255, spec.Light + 48);
					}
				}
				else if(r >= 3 && map.Inside[i])
				{
					// Pillars of 64 by 64 on a regular grid, well clear of the walls
					if(set.Pillars && amount >= 50 && r >= 4 && Mod(gx, 8) < 2 && Mod(gy, 8) < 2 &&
						Open(map, x - Mod(gx, 8) + 1, y - Mod(gy, 8) + 1, 3))
					{
						map.Label[i] = Layout.Solid;
						continue;
					}

					if(r == 3 && set.Border && amount >= 40) spec.FloorTexture = accent.Floor;

					// A raised ceiling in the middle, crossed by beams
					bool beam = amount >= 50 && Mod(gx + shift, spacing + 1) == 0;
					if(set.CeilingDetail && !sky && !beam)
					{
						spec.Ceiling += rise;
						spec.CeilingTexture = accent.Ceiling;
						spec.UpperTexture = trim;
						if(Mod(gx + shift, spacing + 1) == (spacing + 1) / 2 && Mod(gy, 5) < 2)
						{
							spec.CeilingTexture = light;
							spec.Light = Math.Min(255, spec.Light + 40);
						}
					}
				}

				map.Label[i] = map.Add(spec);
			}
		}

		private static int Mod(int a, int b) { return (a % b + b) % b; }

		private static bool Outside(Layout map, int x, int y)
		{
			return x < 0 || y < 0 || x >= map.W || y >= map.H || !map.Inside[y * map.W + x];
		}

		// True when the cells around this one leave room to walk past something put here
		private static bool Open(Layout map, int x, int y, int reach)
		{
			int inside = 0, total = 0;
			for(int dy = -reach; dy <= reach; dy++)
			{
				for(int dx = -reach; dx <= reach; dx++)
				{
					total++;
					if(!Outside(map, x + dx, y + dy) && !map.Keep[(y + dy) * map.W + x + dx]) inside++;
				}
			}
			// Against a straight wall a little over half of the surrounding cells are inside
			return inside * 2 > total;
		}
	}
}
