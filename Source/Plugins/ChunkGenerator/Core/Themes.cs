using System;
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

		public bool Groves;          // trees grow in clumps
		public bool NoBarrels;
		public bool Altars;          // rooms may hold a stepped altar
		public int[] Hanging;        // things that hang from indoor ceilings, not blocking

		public static readonly string[] Names = { "Tech", "Urban", "Hell", "Alien jungle", "Alien desert", "Alien neon", "Pool", "Match sector" };

		/// <summary>The theme as it will be used: names resolved against what is loaded, custom textures swapped in.</summary>
		public static Theme Get(ChunkSettings set, RegionInput input)
		{
			return Get(set.Theme, input).Resolve(set.TextureExists).Override(set.CustomTextures);
		}

		public static Theme Get(string name, RegionInput input)
		{
			if(name == "Urban") return Urban;
			if(name == "Hell") return Hell;
			if(name == "Alien jungle") return AlienJungle;
			if(name == "Alien desert") return AlienDesert;
			if(name == "Alien neon") return AlienNeon;
			if(name == "Pool") return Pool;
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

		// A name such as "INCBRIK1|BRICK7" means the first of these that the loaded resources have.
		// The last one is always a stock Doom 2 name.
		private Theme Resolve(Predicate<string> exists)
		{
			Func<string, string> pick = names =>
			{
				string[] options = names.Split('|');
				if(exists != null)
					foreach(string o in options)
						if(exists(o)) return o;
				return options[options.Length - 1];
			};
			Func<RoomLook[], RoomLook[]> looks = list => Array.ConvertAll(list, l => new RoomLook(pick(l.Wall), pick(l.Floor), pick(l.Ceiling)));

			Theme t = (Theme)MemberwiseClone();
			t.Rooms = looks(Rooms);
			t.Caves = looks(Caves);
			t.Grounds = looks(Grounds);
			t.Liquids = Array.ConvertAll(Liquids, l => new Liquid(pick(l.Flat), l.Special));
			t.LightFlats = Array.ConvertAll(LightFlats, n => pick(n));
			t.Steps = Array.ConvertAll(Steps, n => pick(n));
			return t;
		}

		private Theme Override(IDictionary<TextureSlot, string> custom)
		{
			if(custom == null || custom.Count == 0) return this;

			string wall, floor, second, trim;
			custom.TryGetValue(TextureSlot.Wall, out wall);
			custom.TryGetValue(TextureSlot.Floor, out floor);
			custom.TryGetValue(TextureSlot.SecondFloor, out second);
			custom.TryGetValue(TextureSlot.Trim, out trim);

			// Floors alternate between the two floor slots; an unused slot keeps the theme's own
			Func<RoomLook[], RoomLook[]> looks = list =>
			{
				RoomLook[] result = new RoomLook[Math.Max(2, list.Length)];
				for(int i = 0; i < result.Length; i++)
				{
					RoomLook l = list[i % list.Length];
					string f = (i % 2 == 0 ? floor : second ?? floor) ?? l.Floor;
					result[i] = new RoomLook(wall ?? l.Wall, f, l.Ceiling);
				}
				return result;
			};

			Theme t = (Theme)MemberwiseClone();
			t.Rooms = looks(Rooms);
			t.Caves = looks(Caves);
			t.Grounds = looks(Grounds);
			if(trim != null) t.Steps = new[] { trim };
			return t;
		}

		private static readonly Liquid[] CleanWater = { new Liquid("FWATER1", 0) };

		// The three alien themes follow the look of skillsaw's Ancient Aliens. Only texture names are used,
		// so its textures appear when the aa-tex pack (or the game itself) is loaded as a resource.
		public static readonly Theme AlienJungle = new Theme
		{
			Name = "Alien jungle",
			Rooms = new[]
			{
				new RoomLook("INCBRIK1|BRICK7", "BSTONNF2|RROCK19", "INCBRKF2|FLAT5_4"),
				new RoomLook("INCBRIK3|BRICK5", "GROUND29|FLAT5_5", "INCBRKF2|FLAT1"),
				new RoomLook("INCCMP02|STONE2", "BSTONNF2|FLAT5_4", "CEIL5_G3|CEIL3_5")
			},
			Caves = new[]
			{
				new RoomLook("SLROCK1|ROCK4", "GROUND29|RROCK16", "GROUND29|RROCK16"),
				new RoomLook("SLROCK1|STONE6", "GROUND05|RROCK09", "GROUND05|RROCK09")
			},
			Grounds = new[]
			{
				new RoomLook("SLROCK1|ROCK4", "GROUND02|GRASS2", "F_SKY1"),
				new RoomLook("SLROCK1|ROCK4", "BSTONNF2|RROCK19", "F_SKY1"),
				new RoomLook("INCBRIK1|STONE6", "GROUND03|GRASS1", "F_SKY1")
			},
			Liquids = CleanWater,
			LightFlats = new[] { "CEIL1_2", "CEIL3_4" },
			Steps = new[] { "INCTRIM2|STONE" },
			Doors = new[] { "BIGDOOR5", "BIGDOOR6" },
			Crates = new[] { "CRATE2", "CRATOP1" },
			Lamps = new[] { 45, 56, 44 },
			Nature = new[] { 43, 54, 54, 47 },
			Groves = true
		};

		public static readonly Theme AlienDesert = new Theme
		{
			Name = "Alien desert",
			Rooms = new[]
			{
				new RoomLook("INCBRIK1|BRICK10", "STONDIAG|FLOOR7_1", "INCBRKF1|FLAT5_4"),
				new RoomLook("INCBRIK5|BRICK5", "EGYPFT02|FLAT5_5", "INCBRKF2|FLAT1"),
				new RoomLook("INCDECO2|BROWN96", "GROUND20|FLAT10", "INCBRKF1|CEIL3_5")
			},
			Caves = new[]
			{
				new RoomLook("SLROCK1|BROWNHUG", "GROUND20|FLOOR7_1", "GROUND20|FLOOR7_1"),
				new RoomLook("SLROCK1|TANROCK4", "GROUND29|FLAT10", "GROUND29|FLAT10")
			},
			Grounds = new[]
			{
				new RoomLook("SLROCK1|TANROCK4", "GROUND20|FLAT10", "F_SKY1"),
				new RoomLook("INCBRIK1|BROWNHUG", "GROUND02|MFLR8_2", "F_SKY1"),
				new RoomLook("SLROCK1|TANROCK4", "GROUND35|FLOOR7_1", "F_SKY1")
			},
			Liquids = CleanWater,
			LightFlats = new[] { "CEIL1_3", "CEIL3_4" },
			Steps = new[] { "INCTRIM2|STEP5" },
			Doors = new[] { "BIGDOOR5", "BIGDOOR6" },
			Crates = new[] { "CRATE2", "CRATOP1" },
			Lamps = new[] { 46, 57 },
			Nature = new[] { 43, 47, 47 }
		};

		public static readonly Theme AlienNeon = new Theme
		{
			Name = "Alien neon",
			Rooms = new[]
			{
				new RoomLook("BRGRGY16|COMPSPAN", "DDIAMDP2|FLAT14", "IRON_06|CEIL5_1"),
				new RoomLook("E5MISC01|TEKWALL4", "DDIAMDT2|FLAT23", "IRON_06|CEIL4_1"),
				new RoomLook("LITBLZ50|TEKWALL4", "DDIAMD05|FLAT14", "CEIL5_1")
			},
			Caves = new[]
			{
				new RoomLook("ALNORG_M|SP_ROCK1", "PURPW1|FLAT14", "PURPW1|FLAT14"),
				new RoomLook("ALNRK128|ASHWALL2", "FSCALE04|FLAT1", "FSCALE04|FLAT1")
			},
			Grounds = new[]
			{
				new RoomLook("ALNORG_M|SP_ROCK1", "DDIAMDP2|FLAT14", "F_SKY1"),
				new RoomLook("ALNRK128|ASHWALL2", "PURPW1|FLAT23", "F_SKY1"),
				new RoomLook("ALNORG_M|SP_ROCK1", "IRON_06|FLOOR0_3", "F_SKY1")
			},
			Liquids = new[] { new Liquid("NUKAGE1", 7), new Liquid("FWATER1", 0) },
			LightFlats = new[] { "TLITE6_5", "TLITE6_1" },
			Steps = new[] { "LITBLZ49|SUPPORT2" },
			Doors = new[] { "BIGDOOR2", "BIGDOOR4" },
			Crates = new[] { "CRATE1", "CRATOP2" },
			Lamps = new[] { 44, 55, 2028 },
			Nature = new[] { 44, 55, 2028 }
		};

		// Tiled halls of water. The POOL textures are drawn by TileTextures; the names after the bar
		// stand in where they cannot be added to the map.
		public static readonly Theme Pool = new Theme
		{
			Name = "Pool",
			Rooms = new[]
			{
				new RoomLook("POOLAQUA|COMPBLUE", "POOLAQUA|FLAT14", "POOLAQUA|FLAT14"),
				new RoomLook("POOLWHIT|SHAWN2", "POOLWHIT|FLAT23", "POOLWHIT|FLAT23"),
				new RoomLook("POOLMINT|GRAY5", "POOLMINT|FLAT1", "POOLWHIT|FLAT23")
			},
			// The basins of the pools
			Caves = new[]
			{
				new RoomLook("POOLDEEP|COMPBLUE", "POOLDEEP|FLAT14", "POOLDEEP|FLAT14"),
				new RoomLook("POOLAQUA|COMPBLUE", "POOLAQUA|FLAT14", "POOLAQUA|FLAT14"),
				new RoomLook("POOLNAVY|COMPBLUE", "POOLNAVY|FLOOR1_1", "POOLNAVY|FLOOR1_1")
			},
			Grounds = new[] { new RoomLook("POOLWHIT|SHAWN2", "POOLAQUA|FLAT14", "F_SKY1") },
			Liquids = new[] { new Liquid("FWATER1", 0) },
			LightFlats = new[] { "POOLLITE|TLITE6_5" },
			Steps = new[] { "POOLWHIT|STEP4" },
			Doors = new[] { "BIGDOOR2", "BIGDOOR4" },
			Crates = new[] { "CRATE1", "CRATOP2" },
			Lamps = new[] { 2028 },
			Nature = new[] { 2028 },
			NoBarrels = true
		};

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

		// Marble, flesh and wood after OBLIGE's hell themes, and the black stone, red rock and lava of
		// Deus Vult and Speed of Doom. Where a name has two choices, the first only exists when one of
		// those is loaded as a resource.
		public static readonly Theme Hell = new Theme
		{
			Name = "Hell",
			Rooms = new[]
			{
				new RoomLook("SP_HOT1", "RROCK01", "FLAT1"),
				new RoomLook("GSTFONT1", "CEIL5_2", "RROCK01"),
				new RoomLook("GOTHBRIC|ASHWALL2", "BLACKROK|FLOOR6_1", "CEIL5_2"),
				new RoomLook("A12|ROCKRED1", "FLOOR1_6", "CEIL5_2"),
				new RoomLook("MARBLE2", "FLOOR7_2", "FLOOR7_2"),
				new RoomLook("GSTONE1", "FLAT5_3", "CEIL1_1"),
				new RoomLook("SKINMET2", "FLOOR6_1", "FLAT5_2"),
				new RoomLook("MARBGRAY", "DEM1_5", "FLAT1"),
				new RoomLook("WOOD1", "FLAT5_1", "CEIL1_1"),
				new RoomLook("SKIN2", "SFLR6_1", "SFLR6_4")
			},
			Caves = new[]
			{
				new RoomLook("ROCKRED1", "RROCK01", "RROCK01"),
				new RoomLook("ROCKRED1", "RROCK05", "CEIL5_2"),
				new RoomLook("BLACKASH|ASHWALL2", "RROCK04", "RROCK04"),
				new RoomLook("ASHWALL4", "FLOOR6_1", "FLOOR6_1"),
				new RoomLook("SP_ROCK1", "FLAT5_7", "FLAT5_7")
			},
			Grounds = new[]
			{
				new RoomLook("ROCKRED1", "RROCK01", "F_SKY1"),
				new RoomLook("ASHWALL4", "RROCK04", "F_SKY1"),
				new RoomLook("ROCKRED1", "RROCK05", "F_SKY1"),
				new RoomLook("ASHWALL4", "MFLR8_4", "F_SKY1"),
				new RoomLook("SP_ROCK1", "FLAT5_7", "F_SKY1")
			},
			Liquids = new[] { new Liquid("LAVA1", 16), new Liquid("LAVA1", 16), new Liquid("BLOOD1", 0) },
			LightFlats = new[] { "FLOOR1_7", "TLITE6_6", "CEIL1_3" },
			Steps = new[] { "A12|SP_HOT1", "METAL", "SUPPORT3", "GSTONE1" },
			Doors = new[] { "BIGDOOR7", "BIGDOOR6" },
			Crates = new[] { "SKSPINE1", "FLAT5_2", "SKINMET1", "FLAT5_2" },
			Lamps = new[] { 46, 57, 44, 45, 35, 41 },
			Nature = new[] { 43, 43, 47, 27, 25, 26, 28, 42 },
			Hanging = new[] { 59, 60, 61, 62, 63 },
			Altars = true,
			Groves = true,
			NoBarrels = true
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
