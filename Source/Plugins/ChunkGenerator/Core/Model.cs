using System;
using System.Collections.Generic;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	public enum EdgeKind
	{
		Wall,       // one-sided line, may be buried in rock
		Passage,    // two-sided line leading to a hall or room
		Door,       // two-sided line leading to a door
		Window,     // two-sided line you look, but don't walk, through
		Special     // switches, self-referencing lines and other things to leave alone
	}

	/// <summary>One boundary line of the sector being filled. The sector lies on the right of A to B.</summary>
	public class RegionEdge
	{
		public Pt A, B;
		public EdgeKind Kind;
		public int SourceId;

		public RegionEdge(Pt a, Pt b, EdgeKind kind, int sourceid)
		{
			A = a; B = b; Kind = kind; SourceId = sourceid;
		}
	}

	/// <summary>Something already inside the sector that must be kept clear.</summary>
	public class Obstacle
	{
		public Pt Position;
		public double Radius;

		public Obstacle(Pt p, double radius) { Position = p; Radius = radius; }
	}

	public class RegionInput
	{
		public List<RegionEdge> Edges = new List<RegionEdge>();
		public List<Obstacle> Obstacles = new List<Obstacle>();
		public List<Pt> PlayerStarts = new List<Pt>(); // anywhere nearby, not only in this sector
		public int Floor = 0;
		public int Ceiling = 128;
		public int Light = 160;
		public string FloorTexture = "FLOOR0_1";
		public string CeilingTexture = "CEIL1_1";
		public string WallTexture = "STARTAN2";

		// Used when overhauling a sector that already has a design
		public Dictionary<string, double> WallLengths = new Dictionary<string, double>(); // every wall, step and drop texture seen from inside
		public bool RetextureOnly; // tagged, special or very low sectors get no new geometry
		public bool KeepFloor;     // the floor texture means something, such as damage

		/// <summary>A copy that describes the region as it will look with the new textures.</summary>
		public RegionInput Retextured(TextureSwaps swaps)
		{
			RegionInput copy = (RegionInput)MemberwiseClone();
			copy.WallTexture = TextureSwaps.Apply(swaps.Walls, WallTexture);
			if(!KeepFloor) copy.FloorTexture = TextureSwaps.Apply(swaps.Floors, FloorTexture);
			copy.CeilingTexture = TextureSwaps.Apply(swaps.Ceilings, CeilingTexture);
			return copy;
		}
	}

	public enum ChunkStyle { Cave, Terrain, Rooms, Pool, Storage, Labyrinth }

	public enum TextureSlot { Wall, Floor, SecondFloor, Trim }

	public class ChunkSettings
	{
		public ChunkStyle Style = ChunkStyle.Cave;
		public string Theme = "Tech";
		public int Seed = 1;
		public int Detail = 1;          // 0 = coarse, 1 = normal, 2 = fine
		public int HeightVariation = 50; // percent
		public int Liquid = 30;          // percent
		public int Density = 50;         // how much rock / how many features, percent
		public bool OpenSky = false;
		public int Water;                // see Flooding: dry, wading or underwater
		public bool Doors = true;        // rooms style: real doors in some doorways
		public int Monsters = 40;        // percent
		public int MonsterTier = 4;      // 1..9, Oblige's "level" of a monster
		public int Items = 40;           // percent
		public int Decorations = 40;     // percent
		public int Clearance = 128;      // kept free in front of doors and halls

		public bool SwimmableWater = true; // false where the map format has no 3D floors

		// Overhaul only
		public bool Retexture = true;
		public bool Ribs = true, Border = true, CeilingDetail = true, Pillars = true;
		public bool NoBarrels;

		// Textures that replace the theme's own, by slot
		public Dictionary<TextureSlot, string> CustomTextures;
		public System.Predicate<string> TextureExists; // null if unknown: stock names are used

		public ChunkSettings Clone() { return (ChunkSettings)MemberwiseClone(); }
	}

	public class SectorSpec
	{
		public int Floor, Ceiling, Light, Special;
		public string FloorTexture, CeilingTexture;
		public string WallTexture;   // one-sided walls facing this sector
		public string LowerTexture;  // the step up onto this sector
		public string UpperTexture;  // the drop of this sector's ceiling
		public bool IsDoor;
		public int Centerpiece;      // a thing to stand in the middle, or 0
		public bool Water;           // filled with water up to WaterSurface
		public int WaterSurface;
		public bool NoThings;        // nothing is placed on top, such as a crate
		public bool AirPocket;       // tall enough to stand above the water
		public int Tint, Fade;       // UDMF light and fog colors, 0 for none

		public SectorSpec Clone() { return (SectorSpec)MemberwiseClone(); }

		public string Key
		{
			get
			{
				return Floor + "," + Ceiling + "," + Light + "," + Special + "," + FloorTexture + "," + CeilingTexture + "," +
					WallTexture + "," + LowerTexture + "," + UpperTexture + "," + IsDoor + "," + Centerpiece + "," + Water + "," + WaterSurface + "," + NoThings + "," + AirPocket + "," + Tint + "," + Fade;
			}
		}
	}

	public class PlanSide
	{
		public string Upper = "-", Middle = "-", Lower = "-";
		public int OffsetX = 0;
	}

	public class PlanLine
	{
		public int V1, V2;
		public int Front = Plan.NoSector;   // sector on the right of V1 to V2
		public int Back = Plan.NoSector;
		public int SourceId = -1;           // >= 0: a piece of an existing boundary line
		public PlanSide FrontSide = new PlanSide();
		public PlanSide BackSide = new PlanSide();
		public bool DoorUse;                // using this line opens the door behind it
		public bool DoorTrack;
		public bool LowerUnpegged;
	}

	public class PlanThing
	{
		public Pt Position;
		public int Type;
		public int Angle;
		public bool Easy = true, Medium = true, Hard = true;
		public double Radius;
		public bool IsMonster;
	}

	/// <summary>A piece of finished floor, used to work out where things can stand.</summary>
	public class Face
	{
		public Pt A, B, C;
		public int Sector;

		public double Area { get { return Math.Abs(Pt.Orient(A, B, C)) * 0.5; } }
		public Pt Centroid { get { return new Pt((A.X + B.X + C.X) / 3, (A.Y + B.Y + C.Y) / 3); } }

		public bool Contains(Pt p)
		{
			double a = Pt.Orient(A, B, p), b = Pt.Orient(B, C, p), c = Pt.Orient(C, A, p);
			return (a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0);
		}
	}

	/// <summary>Everything that will be added to the map. Sector 0 is the original sector.</summary>
	public class Plan
	{
		public const int NoSector = -1;

		public List<Pt> Vertices = new List<Pt>();
		public List<PlanLine> Lines = new List<PlanLine>();
		public List<SectorSpec> Sectors = new List<SectorSpec>();
		public List<PlanThing> Things = new List<PlanThing>();
		public List<Face> Faces = new List<Face>();   // for previews and thing placement
		public List<string> Warnings = new List<string>();
		public bool Connected = true;
		public int SeedUsed;
		public TextureSwaps Swaps; // set when overhauling: sector 0 and its walls are retextured
	}
}
