using System.Collections.Generic;

// Texture, liquid, monster and pickup choices follow OBLIGE 7.70 by Andrew Apted
// (games/doom/themes.lua, materials.lua, monsters.lua), GPL version 2 or later.

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	public class Liquid
	{
		public string Flat;
		public int Special;   // Doom format sector special
		public Liquid(string flat, int special) { Flat = flat; Special = special; }
	}

	public class RoomLook
	{
		public string Wall, Floor, Ceiling;
		public RoomLook(string wall, string floor, string ceiling) { Wall = wall; Floor = floor; Ceiling = ceiling; }
	}

	public class Theme
	{
		public string Name;
		public RoomLook[] Rooms;
		public RoomLook[] Caves;     // rock wall, cave floor, rock ceiling
		public RoomLook[] Grounds;   // outdoor: cliff wall, ground flat, unused
		public Liquid[] Liquids;
		public string[] LightFlats;
		public string[] Steps;
		public string[] Doors;       // 128 wide door textures
		public string[] Crates;      // wall texture and top flat, in pairs
		public int[] Lamps;          // blocking decorations, radius 16
		public int[] Nature;         // outdoor decorations

		public static readonly string[] Names = { "Tech", "Urban", "Hell", "Match sector" };

		public static Theme Get(string name, RegionInput input)
		{
			if(name == "Urban") return Urban;
			if(name == "Hell") return Hell;
			if(name == "Match sector")
			{
				RoomLook own = new RoomLook(input.WallTexture, input.FloorTexture, input.CeilingTexture);
				return new Theme
				{
					Name = name, Rooms = new[] { own }, Caves = new[] { own }, Grounds = new[] { own },
					Liquids = Tech.Liquids, LightFlats = Tech.LightFlats, Steps = new[] { input.WallTexture },
					Doors = Tech.Doors, Crates = Tech.Crates, Lamps = Tech.Lamps, Nature = Tech.Nature
				};
			}
			return Tech;
		}

		public static readonly Theme Tech = new Theme
		{
			Name = "Tech",
			Rooms = new[]
			{
				new RoomLook("STARTAN3", "FLOOR4_8", "CEIL3_5"),
				new RoomLook("STARG3", "FLOOR5_1", "CEIL5_1"),
				new RoomLook("STARGR1", "FLOOR0_3", "FLAT4"),
				new RoomLook("TEKWALL4", "FLAT14", "CEIL4_1"),
				new RoomLook("COMPSPAN", "FLAT23", "CEIL5_1"),
				new RoomLook("BROWN1", "FLOOR0_1", "CEIL3_5"),
				new RoomLook("GRAY5", "FLAT1", "FLAT18")
			},
			Caves = new[]
			{
				new RoomLook("ASHWALL2", "FLOOR6_2", "FLOOR6_2"),
				new RoomLook("TANROCK4", "FLAT10", "FLAT10"),
				new RoomLook("ROCK4", "RROCK16", "RROCK16")
			},
			Grounds = new[]
			{
				new RoomLook("ROCK4", "GRASS2", "F_SKY1"),
				new RoomLook("BROWNHUG", "FLOOR7_1", "F_SKY1"),
				new RoomLook("ASHWALL2", "MFLR8_2", "F_SKY1")
			},
			Liquids = new[] { new Liquid("NUKAGE1", 7), new Liquid("FWATER1", 0), new Liquid("SLIME01", 0) },
			LightFlats = new[] { "TLITE6_1", "TLITE6_5", "CEIL3_4", "CEIL1_2" },
			Steps = new[] { "STEP4", "STEP1", "SUPPORT2" },
			Doors = new[] { "BIGDOOR2", "BIGDOOR4", "BIGDOOR3" },
			Crates = new[] { "CRATE1", "CRATOP2", "CRATE2", "CRATOP1" },
			Lamps = new[] { 2028, 48 },
			Nature = new[] { 43, 47 }
		};

		public static readonly Theme Urban = new Theme
		{
			Name = "Urban",
			Rooms = new[]
			{
				new RoomLook("BRICK7", "FLOOR0_6", "CEIL1_1"),
				new RoomLook("BIGBRIK2", "FLAT5_4", "FLAT1"),
				new RoomLook("STONE2", "FLAT5_5", "CEIL3_5"),
				new RoomLook("WOOD5", "FLOOR4_6", "CEIL1_1"),
				new RoomLook("BRICK10", "FLAT8", "FLAT5_4"),
				new RoomLook("MODWALL3", "FLOOR0_3", "FLAT19")
			},
			Caves = new[]
			{
				new RoomLook("BROWNHUG", "FLOOR7_1", "FLOOR7_1"),
				new RoomLook("STONE6", "RROCK09", "RROCK09")
			},
			Grounds = new[]
			{
				new RoomLook("BRICK5", "RROCK19", "F_SKY1"),
				new RoomLook("STONE6", "GRASS1", "F_SKY1"),
				new RoomLook("BRICK7", "FLAT5_4", "F_SKY1")
			},
			Liquids = new[] { new Liquid("FWATER1", 0), new Liquid("SLIME01", 0) },
			LightFlats = new[] { "CEIL1_3", "CEIL1_2", "TLITE6_4" },
			Steps = new[] { "STEP5", "STEP6", "STONE" },
			Doors = new[] { "BIGDOOR5", "BIGDOOR6" },
			Crates = new[] { "CRATE2", "CRATOP1", "CRATWIDE", "CRATOP1" },
			Lamps = new[] { 2028, 35 },
			Nature = new[] { 54, 43 }
		};

		public static readonly Theme Hell = new Theme
		{
			Name = "Hell",
			Rooms = new[]
			{
				new RoomLook("MARBLE2", "FLOOR7_2", "FLOOR7_2"),
				new RoomLook("GSTONE1", "FLAT5_3", "CEIL1_1"),
				new RoomLook("SKINMET2", "FLOOR6_1", "FLAT5_2"),
				new RoomLook("MARBGRAY", "DEM1_5", "FLAT1"),
				new RoomLook("SP_HOT1", "FLAT5_6", "FLOOR6_1")
			},
			Caves = new[]
			{
				new RoomLook("ASHWALL4", "FLOOR6_1", "FLOOR6_1"),
				new RoomLook("SP_ROCK1", "FLAT5_7", "FLAT5_7"),
				new RoomLook("ROCKRED1", "RROCK05", "RROCK05")
			},
			Grounds = new[]
			{
				new RoomLook("ASHWALL4", "MFLR8_4", "F_SKY1"),
				new RoomLook("SP_ROCK1", "FLAT5_7", "F_SKY1"),
				new RoomLook("ROCKRED1", "FLOOR6_1", "F_SKY1")
			},
			Liquids = new[] { new Liquid("LAVA1", 16), new Liquid("BLOOD1", 0), new Liquid("RROCK05", 0) },
			LightFlats = new[] { "FLAT5_3", "CEIL1_3", "TLITE6_6" },
			Steps = new[] { "METAL", "SUPPORT3", "GSTONE1" },
			Doors = new[] { "BIGDOOR7", "BIGDOOR6" },
			Crates = new[] { "SKSPINE1", "FLAT5_2", "SKINMET1", "FLAT5_2" },
			Lamps = new[] { 44, 45, 46 },
			Nature = new[] { 43, 47, 27 }
		};
	}

	public class MonsterInfo
	{
		public string Name;
		public int Type, Radius, Height, Health;
		public double Level, Prob, Density;
		public bool Flies;

		private MonsterInfo(string name, int type, int radius, int height, double level, double prob, int health, double density)
		{
			Name = name; Type = type; Radius = radius; Height = height; Level = level; Prob = prob; Health = health; Density = density;
		}

		public static readonly MonsterInfo[] All =
		{
			new MonsterInfo("zombie", 3004, 20, 56, 1, 50, 20, 1.5),
			new MonsterInfo("shooter", 9, 20, 56, 2, 90, 30, 1.0),
			new MonsterInfo("imp", 3001, 20, 56, 1, 140, 60, 1.0),
			new MonsterInfo("skull", 3006, 16, 56, 2, 25, 100, 0.5),
			new MonsterInfo("demon", 3002, 30, 56, 2, 50, 150, 0.85),
			new MonsterInfo("spectre", 58, 30, 56, 2.8, 20, 150, 0.5),
			new MonsterInfo("gunner", 65, 20, 56, 3, 60, 70, 0.75),
			new MonsterInfo("caco", 3005, 31, 56, 3, 30, 400, 0.6),
			new MonsterInfo("knight", 69, 24, 64, 4, 26, 500, 0.75),
			new MonsterInfo("mancubus", 67, 48, 64, 4.3, 20, 600, 0.32),
			new MonsterInfo("revenant", 66, 20, 64, 4.6, 28, 300, 0.6),
			new MonsterInfo("arachnotron", 68, 64, 64, 5, 12, 500, 0.5),
			new MonsterInfo("pain elemental", 71, 31, 56, 5.5, 10, 900, 0.1),
			new MonsterInfo("baron", 3003, 24, 64, 6, 6.4, 1000, 0.3),
			new MonsterInfo("vile", 64, 20, 56, 6.5, 5, 700, 0.15),
			new MonsterInfo("cyberdemon", 16, 40, 110, 7, 1.6, 4000, 0.1),
			new MonsterInfo("mastermind", 7, 128, 100, 9, 1.0, 3000, 0.1)
		};
	}
}
