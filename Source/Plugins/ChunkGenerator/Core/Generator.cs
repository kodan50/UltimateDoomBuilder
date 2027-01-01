using System;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	public static class Generator
	{
		private const int MaxCells = 30000;

		/// <summary>Builds a chunk for the region. The same input and settings give the same result.</summary>
		public static Plan Generate(RegionInput input, ChunkSettings settings)
		{
			if(input.Edges.Count < 3) throw new InvalidOperationException("The sector does not have a closed outline.");
			if(settings.Style == ChunkStyle.Pool) return Pool(input, settings);
			return Build(input, settings);
		}

		// A pool room replaces the look of the whole sector, not just what is generated in it
		private static Plan Pool(RegionInput input, ChunkSettings settings)
		{
			ChunkSettings set = settings.Clone();
			set.Theme = "Pool";
			set.NoBarrels = true;
			Theme theme = Theme.Get(set, input);
			RoomLook look = theme.Rooms[(set.Seed & 0x7FFFFFFF) % theme.Rooms.Length];

			TextureSwaps swaps = new TextureSwaps();
			foreach(string wall in input.WallLengths.Keys)
				if(!Overhaul.KeepWall(wall)) swaps.Walls[wall] = look.Wall;

			RegionInput tiled = (RegionInput)input.Retextured(swaps);
			tiled.WallTexture = look.Wall;
			tiled.FloorTexture = look.Floor;
			tiled.CeilingTexture = input.CeilingTexture == "F_SKY1" ? "F_SKY1" : look.Ceiling;
			tiled.Light = Math.Max(input.Light, 192);

			Plan plan = Build(tiled, set);
			plan.Swaps = swaps;
			if(!set.SwimmableWater && set.Liquid > 0) plan.Warnings.Add("Swimmable water needs a UDMF map, so the pools have water textures on their floors.");
			return plan;
		}

		private static Plan Build(RegionInput input, ChunkSettings settings)
		{
			Plan best = null;
			for(int attempt = 0; attempt < 8; attempt++)
			{
				int seed = unchecked(settings.Seed + attempt * 7919);

				// If new seeds alone do not help, ease off on whatever can get in the way
				ChunkSettings eased = settings;
				if(attempt >= 4)
				{
					eased = settings.Clone();
					int keep = 7 - attempt; // 3, 2, 1, 0 quarters
					eased.Density = settings.Density * keep / 4;
					eased.HeightVariation = settings.HeightVariation * keep / 4;
					if(attempt == 7) { eased.Liquid = 0; eased.Doors = false; eased.Detail = 2; }
				}

				Plan plan = Attempt(input, eased, seed);
				plan.SeedUsed = seed;
				if(plan.Connected) return plan;
				if(best == null) best = plan;

				// No seed can help when the sector itself is too narrow to walk through
				if(attempt == 0 && !OutlineConnected(input)) break;
			}

			best.Warnings.Add(OutlineConnected(input) ?
				"Some doorways or halls may not be reachable from each other. Try another seed or less rock." :
				"The sector is too narrow in places to walk between all of its doorways and halls.");
			return best;
		}

		/// <summary>True when the bare sector, with nothing generated in it, can be walked from end to end.</summary>
		internal static bool OutlineConnected(RegionInput input)
		{
			Layout map = new Layout(input, 32, 0);
			return new Mesher(map).Build(0, false, new Rng(1)).Plan.Connected;
		}

		private static Plan Attempt(RegionInput input, ChunkSettings settings, int seed)
		{
			Rng rng = new Rng(seed);
			int cell = CellSize(input, settings);

			int clearance = settings.Clearance;
			string warning = null;
			Layout map = new Layout(input, cell, clearance);

			// In a small sector the doorway clearances can swallow everything
			while(clearance > 48 && FreeCells(map) * cell * cell < 192 * 192)
			{
				clearance = Math.Max(48, clearance / 2);
				map = new Layout(input, cell, clearance);
				warning = "The sector is small, so less space was kept clear around its doorways.";
			}

			ChunkSettings set = settings.Clone();
			set.Clearance = clearance;
			if(set.Water == Flooding.Underwater) set.Doors = false;
			Theme theme = Theme.Get(set, input);

			double jitter = 0;
			switch(set.Style)
			{
				case ChunkStyle.Cave: CaveStyle.Generate(map, set, theme, rng); jitter = 0.22; break;
				case ChunkStyle.Terrain: TerrainStyle.Generate(map, set, theme, rng); jitter = 0.25; break;
				case ChunkStyle.Pool: PoolStyle.Generate(map, set, theme, rng); break;
				case ChunkStyle.Storage: StorageStyle.Generate(map, set, theme, rng); break;
				case ChunkStyle.Labyrinth: LabyrinthStyle.Generate(map, set, theme, rng); break;
				default: RoomStyle.Generate(map, set, theme, rng); break;
			}

			MeshResult mesh = new Mesher(map).Build(jitter, set.Style == ChunkStyle.Cave || set.Style == ChunkStyle.Terrain, rng);
			new Populator(map, mesh, set, theme, new Rng(seed ^ 0x5F3759DF)).Populate();

			if(set.Style != ChunkStyle.Pool) Flooding.Apply(mesh.Plan, input, set); // pool rooms have their own water
			if(warning != null) mesh.Plan.Warnings.Add(warning);
			return mesh.Plan;
		}

		private static int CellSize(RegionInput input, ChunkSettings set)
		{
			int cell;
			if(set.Style == ChunkStyle.Pool || set.Style == ChunkStyle.Storage || set.Style == ChunkStyle.Labyrinth) cell = 32;
			else if(set.Style == ChunkStyle.Rooms) cell = set.Detail == 0 ? 64 : 32;
			else cell = set.Detail == 0 ? 96 : (set.Detail == 1 ? 64 : 48);

			double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
			foreach(RegionEdge e in input.Edges)
			{
				minx = Math.Min(minx, e.A.X); maxx = Math.Max(maxx, e.A.X);
				miny = Math.Min(miny, e.A.Y); maxy = Math.Max(maxy, e.A.Y);
			}
			while((maxx - minx) * (maxy - miny) / ((double)cell * cell) > MaxCells) cell *= 2;
			return cell;
		}

		private static int FreeCells(Layout map)
		{
			int count = 0;
			for(int i = 0; i < map.Count; i++) if(map.Inside[i] && !map.Keep[i]) count++;
			return count;
		}
	}
}
