using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using CodeImp.DoomBuilder.ChunkGenerator;

// Checks the chunk generator's output for every style over a set of awkward sector shapes,
// and writes preview pictures. Run with run-tests.cmd.
internal static class Program
{
	private static int failures, runs, narrow;

	private static int Main(string[] args)
	{
		string outdir = args.Length > 0 ? args[0] : "previews";
		Directory.CreateDirectory(outdir);
		int seeds = args.Length > 1 ? int.Parse(args[1]) : 12;

		Dictionary<string, RegionInput> shapes = Shapes.All();
		Stopwatch watch = Stopwatch.StartNew();
		List<string> unconnected = new List<string>();

		foreach(KeyValuePair<string, RegionInput> shape in shapes)
		{
			foreach(ChunkStyle style in new[] { ChunkStyle.Cave, ChunkStyle.Terrain, ChunkStyle.Rooms, ChunkStyle.Pool, ChunkStyle.Storage, ChunkStyle.Labyrinth })
			{
				for(int seed = 1; seed <= seeds; seed++)
				{
					ChunkSettings set = new ChunkSettings { Style = style, Seed = seed, Theme = Theme.Names[seed % Theme.Names.Length], Detail = seed % 3 == 0 ? 2 : (seed % 5 == 0 ? 0 : 1) };
					if(seed > 6)
					{
						set.HeightVariation = (seed * 37) % 101;
						set.Density = (seed * 53) % 101;
						set.Liquid = (seed * 71) % 101;
						set.Monsters = 100; set.Items = 100; set.Decorations = 100; set.MonsterTier = 9;
						set.OpenSky = seed % 2 == 0;
					}

					string name = shape.Key + "_" + style + "_" + seed;
					runs++;
					try
					{
						Plan plan = Generator.Generate(shape.Value, set);
						Validate(name, shape.Value, plan);
						if(!plan.Connected) unconnected.Add(name);

						Plan again = Generator.Generate(shape.Value, set);
						if(Fingerprint(plan) != Fingerprint(again)) Fail(name, "not deterministic");

						if(seed <= 3)
							using(Bitmap b = PreviewRenderer.Render(shape.Value, plan, 800, 800))
								b.Save(Path.Combine(outdir, name + ".png"), ImageFormat.Png);
					}
					catch(Exception e)
					{
						Fail(name, e.ToString());
					}
				}
			}
		}

		// At the default settings terrain must produce ponds and outcrops at least some of the time
		int ponds = 0, outcrops = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			Plan plan = Generator.Generate(shapes["large"], new ChunkSettings { Style = ChunkStyle.Terrain, Seed = seed });
			if(plan.Sectors.Any(s => s.FloorTexture == "NUKAGE1" || s.FloorTexture == "FWATER1" || s.FloorTexture == "SLIME01")) ponds++;
			if(plan.Sectors.Any(s => s.Floor >= shapes["large"].Floor + 64)) outcrops++;
		}
		runs++;
		Console.WriteLine("default terrain: ponds in {0}/20 maps, outcrops in {1}/20", ponds, outcrops);
		if(ponds < 10 || outcrops < 10) Fail("terrain features", "ponds or outcrops almost never appear");

		// Every theme in every style, with stock names, preferred names and custom textures
		foreach(string theme in Theme.Names)
			foreach(ChunkStyle style in new[] { ChunkStyle.Cave, ChunkStyle.Terrain, ChunkStyle.Rooms })
				for(int seed = 1; seed <= 6; seed++)
				{
					ChunkSettings s = new ChunkSettings { Style = style, Theme = theme, Seed = seed, OpenSky = seed % 2 == 0 };
					Plan stock = Generator.Generate(shapes["large"], s);
					runs++;
					if(stock.Sectors.Any(x => x.FloorTexture.Contains("|") || x.WallTexture != null && x.WallTexture.Contains("|"))) Fail(theme, "unresolved texture name");
					s.TextureExists = n => true;
					if(Generator.Generate(shapes["large"], s).Sectors.Any(x => x.FloorTexture.Contains("|"))) Fail(theme, "unresolved preferred name");
					s.CustomTextures = new Dictionary<TextureSlot, string> { { TextureSlot.Wall, "CGWALL" }, { TextureSlot.Floor, "CGFLOOR" } };
					Plan custom = Generator.Generate(shapes["large"], s);
					if(!custom.Sectors.Any(x => x.FloorTexture == "CGFLOOR")) Fail(theme + " " + style, "custom floor unused");
				}

		// Groves must appear and leave room to walk between the trunks
		int mosttrees = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			Plan plan = Generator.Generate(shapes["large"], new ChunkSettings { Style = ChunkStyle.Terrain, Theme = "Alien jungle", Seed = seed });
			List<PlanThing> trees = plan.Things.Where(t => t.Type == 43 || t.Type == 54 || t.Type == 47).ToList();
			mosttrees = Math.Max(mosttrees, trees.Count);
			for(int i = 0; i < trees.Count; i++)
				for(int j = i + 1; j < trees.Count; j++)
					if(Pt.Distance(trees[i].Position, trees[j].Position) < trees[i].Radius + trees[j].Radius + 39) Fail("groves", "trees too close");
		}
		runs++;
		Console.WriteLine("alien jungle: up to {0} trees", mosttrees);
		if(mosttrees < 12) Fail("groves", "hardly any trees");

		// Hell builds altars that can be climbed, and hangs bodies indoors
		int altars = 0, bodies = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			Plan plan = Generator.Generate(shapes["large"], new ChunkSettings { Style = ChunkStyle.Rooms, Theme = "Hell", Seed = seed, Decorations = 60 });
			foreach(SectorSpec top in plan.Sectors.Where(x => x.Centerpiece != 0))
			{
				altars++;
				int index = plan.Sectors.IndexOf(top);
				if(!plan.Lines.Any(l => (l.Front == index && l.Back >= 0 && Math.Abs(plan.Sectors[l.Back].Floor - top.Floor) <= 24) ||
					(l.Back == index && Math.Abs(plan.Sectors[l.Front].Floor - top.Floor) <= 24))) Fail("altar " + seed, "no step up to it");
			}
			bodies += plan.Things.Count(t => t.Type >= 59 && t.Type <= 63);
		}
		runs++;
		Console.WriteLine("hell: {0} altars and {1} hanging bodies in 20 maps", altars, bodies);
		if(altars < 10 || bodies < 20) Fail("hell", "altars or hanging bodies almost never appear");

		// Pool rooms have water that can be walked into and out of, and tiles that are all drawn
		int wet = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			RegionInput room = shapes["large"];
			Plan plan = Generator.Generate(room, new ChunkSettings { Style = ChunkStyle.Pool, Seed = seed, HeightVariation = 100, TextureExists = n => TileTextures.Has(n) });
			if(plan.Sectors.Any(x => x.Water)) wet++;
			foreach(PlanLine l in plan.Lines.Where(x => x.Front >= 0 && x.Back >= 0))
				if(Math.Abs(plan.Sectors[l.Front].Floor - plan.Sectors[l.Back].Floor) > 24) { Fail("pool " + seed, "step too high to climb"); break; }
			foreach(PlanThing t in plan.Things)
				if(plan.Faces.Any(f => f.Contains(t.Position) && plan.Sectors[f.Sector].Water && InFace(f, t.Position) && Pt.Orient(f.A, f.B, t.Position) > 1 && Pt.Orient(f.B, f.C, t.Position) > 1 && Pt.Orient(f.C, f.A, t.Position) > 1)) { Fail("pool " + seed, "thing under water"); break; }
		}
		runs++;
		Console.WriteLine("pool rooms: water in {0}/20", wet);
		if(wet < 18) Fail("pool", "pools almost never appear");
		foreach(string tile in TileTextures.Names)
			using(Bitmap b = TileTextures.Draw(tile))
			{
				if(b.Width != 64) Fail(tile, "bad size");
				b.Save(Path.Combine(outdir, tile + ".png"), ImageFormat.Png);
			}

		// Textures go into a map's WAD without disturbing what is there
		string wad = Path.Combine(args.Length > 0 ? args[0] : ".", "map.wad");
		using(BinaryWriter w = new BinaryWriter(File.Create(wad)))
		{
			// MAP01 marker and one lump of three bytes
			w.Write(System.Text.Encoding.ASCII.GetBytes("PWAD")); w.Write(2); w.Write(15);
			w.Write(new byte[] { 9, 8, 7 });
			w.Write(12); w.Write(0); w.Write(System.Text.Encoding.ASCII.GetBytes("MAP01\0\0\0"));
			w.Write(12); w.Write(3); w.Write(System.Text.Encoding.ASCII.GetBytes("TEXTMAP\0"));
		}
		TextureWad.Embed(wad, new Dictionary<string, byte[]> { { "CGAAAAAA", new byte[] { 1, 2, 3 } } });
		TextureWad.Embed(wad, new Dictionary<string, byte[]> { { "CGBBBBBB", new byte[] { 4 } }, { "CGAAAAAA", new byte[] { 5, 6 } } });
		Dictionary<string, byte[]> read = TextureWad.Read(wad);
		runs++;
		if(read.Count != 2 || read["CGAAAAAA"].Length != 2 || read["CGBBBBBB"][0] != 4) Fail("texture wad", "textures lost or doubled");
		byte[] file = File.ReadAllBytes(wad);
		int directory = BitConverter.ToInt32(file, 8), count = BitConverter.ToInt32(file, 4);
		List<string> names = new List<string>();
		for(int i = 0; i < count; i++) names.Add(System.Text.Encoding.ASCII.GetString(file, directory + i * 16 + 8, 8).TrimEnd('\0'));
		int textmap = BitConverter.ToInt32(file, directory + 16);
		if(string.Join(",", names.ToArray()) != "MAP01,TEXTMAP,TX_START,CGAAAAAA,CGBBBBBB,TX_END" || file[textmap] != 9 || file[textmap + 2] != 7)
			Fail("texture wad", "map lumps disturbed: " + string.Join(",", names.ToArray()));

		// A warehouse has both piles and loose boxes, and nothing stands on a crate
		int stocked = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			RegionInput room = shapes["large"];
			Plan plan = Generator.Generate(room, new ChunkSettings { Style = ChunkStyle.Storage, Seed = seed });
			if(plan.Sectors.Count(x => x.NoThings && x.Floor - room.Floor >= 64) > 5 && plan.Sectors.Any(x => x.NoThings && x.Floor - room.Floor < 64)) stocked++;
			if(plan.Sectors.Any(x => x.Floor > x.Ceiling)) Fail("storage " + seed, "crate through the ceiling");
		}
		runs++;
		Console.WriteLine("storage: piles and loose boxes in {0}/20", stocked);
		if(stocked < 18) Fail("storage", "crates almost never appear");

		// Areas built beyond a line stay clear of the map and still generate
		List<Segment> existing = new List<Segment>();
		Action<double, double, double, double> line = (x1, y1, x2, y2) => existing.Add(new Segment(new Pt(x1, y1), new Pt(x2, y2)));
		// A room below the x axis, and another room in the way further north
		line(-256, 0, 256, 0); line(256, 0, 256, -256); line(256, -256, -256, -256); line(-256, -256, -256, 0);
		line(-320, 640, 192, 640); line(192, 640, 192, 960); line(192, 960, -320, 960); line(-320, 960, -320, 640);
		int built = 0, clear = 0;
		for(int seed = 1; seed <= 30; seed++)
		{
			// West to east, so that the area goes north
			Expansion e = Expansion.Build(existing, new Pt(-256, 0), new Pt(256, 0), new ExpansionSettings { Width = 2048, Depth = 2048, Irregularity = seed % 4 * 30, Seed = seed });
			RegionInput area = new RegionInput { Ceiling = 192 };
			bool ok = true;
			for(int l = 0; l < e.Loops.Count; l++)
			{
				List<Pt> loop = e.Loops[l];
				for(int i = 0; i < (l == 0 ? loop.Count - 1 : loop.Count); i++)
				{
					Pt p = loop[i], q = loop[(i + 1) % loop.Count];
					area.Edges.Add(new RegionEdge(p, q, EdgeKind.Wall, area.Edges.Count));
					for(int t = 0; t <= 16; t++)
					{
						Pt m = p + (q - p) * (t / 16.0);
						if(m.Y < -0.01 || (m.X > -320 && m.X < 192 && m.Y > 640 && m.Y < 960)) ok = false;
					}
				}
			}
			area.Edges.Add(new RegionEdge(e.OpeningEnd, e.OpeningStart, EdgeKind.Passage, area.Edges.Count));
			if(ok && e.OpeningStart.X == -64 && e.OpeningEnd.X == 64) clear++;
			Plan plan = Generator.Generate(area, new ChunkSettings { Style = (ChunkStyle)(seed % 2 == 0 ? 2 : 0), Seed = seed });
			if(plan.Connected && plan.Sectors.Count > 3) built++;
			else Console.WriteLine("beyond {0}: connected {1}, {2} sectors, area {3}", seed, plan.Connected, plan.Sectors.Count, e.Area);
		}
		runs++;
		Console.WriteLine("beyond a line: {0}/30 clear of the map, {1}/30 generated", clear, built);
		if(clear != 30 || built < 28) Fail("beyond", "areas overlap or do not generate");

		// A flooded labyrinth has water everywhere and chambers with air above it
		int mazes = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			RegionInput hall = shapes["large"];
			Plan plan = Generator.Generate(hall, new ChunkSettings { Style = ChunkStyle.Labyrinth, Water = Flooding.Underwater, Liquid = 40, Seed = seed });
			if(plan.Connected && plan.Sectors.Count > 20 && plan.Sectors.Any(x => x.AirPocket && x.Ceiling - x.WaterSurface >= 64) &&
				plan.Sectors.Where(x => !x.IsDoor && x.Ceiling > x.Floor).All(x => x.Water && x.WaterSurface < x.Ceiling)) mazes++;
		}
		runs++;
		Console.WriteLine("underwater labyrinth: sound in {0}/20", mazes);
		if(mazes < 18) Fail("labyrinth", "no maze or no air");

		// Doors are never taller than their picture, however tall the rooms are, and rooms differ
		int doorlines = 0, toohigh = 0, varied = 0;
		for(int seed = 1; seed <= 20; seed++)
		{
			Plan plan = Generator.Generate(shapes["large"], new ChunkSettings { Style = ChunkStyle.Rooms, HeightVariation = 100, Doors = true, Seed = seed });
			foreach(PlanLine l in plan.Lines.Where(x => x.DoorUse))
			{
				SectorSpec door = plan.Sectors[l.Back];
				doorlines++;
				if(plan.Sectors[l.Front].Ceiling - door.Floor > RoomStyle.DoorHeight(door.UpperTexture)) toohigh++;
			}
			if(plan.Sectors.Where(x => !x.IsDoor).Select(x => x.Ceiling - x.Floor).Distinct().Count() >= 4) varied++;
		}
		runs++;
		Console.WriteLine("doors: {0} faces, {1} taller than their picture; {2}/20 maps with varied rooms", doorlines, toohigh, varied);
		if(doorlines < 20 || toohigh != 0) Fail("doors", "door picture would repeat");
		if(varied < 15) Fail("rooms", "ceilings all alike");

		// The texture library keeps textures between sessions, and recoloring makes a new one
		string shelf = Path.Combine(args.Length > 0 ? args[0] : ".", "library");
		if(Directory.Exists(shelf)) Directory.Delete(shelf, true);
		TextureLibrary library = new TextureLibrary(shelf);
		MemoryStream big = new MemoryStream();
		using(Bitmap b = TileTextures.Draw(TileTextures.Aqua)) b.Save(big, ImageFormat.Png);
		CustomTexture made = TextureLibrary.Make(big.ToArray(), "aqua tiles", null);
		library.Save(made);
		CustomTexture red = TextureLibrary.Adjust(made, 0, 150);
		library.Save(red);
		List<CustomTexture> kept = library.All();
		runs++;
		if(kept.Count != 2 || made.Picture.Width != 128 || red.Name == made.Name || !kept.Any(t => t.Prompt == "aqua tiles")) Fail("library", "textures not kept");
		Color was = made.Picture.GetPixel(20, 20), now = red.Picture.GetPixel(20, 20);
		if(!(was.B > was.R && now.R > now.B)) Fail("library", "hue did not turn: " + was + " " + now);
		library.Delete(made.Name);
		if(library.All().Count != 1) Fail("library", "delete failed");

		int fuzzcount = args.Length > 2 ? int.Parse(args[2]) : 600;

		// Overhauling existing sectors
		List<RegionInput> inputs = shapes.Values.ToList();
		for(int n = 0; n < fuzzcount / 2; n++) inputs.Add(Fuzz.Make(n));
		int detailed = 0, blocked = 0;
		for(int n = 0; n < inputs.Count; n++)
		{
			RegionInput input = inputs[n];
			input.WallLengths["STARTAN2"] = 1000;
			input.WallLengths["BROWN1"] = 100;
			input.WallLengths["SW1EXIT"] = 64;
			ChunkSettings set = new ChunkSettings
			{
				Seed = n, Theme = Theme.Names[n % Theme.Names.Length], Density = n % 5 * 25, Liquid = n * 71 % 101,
				HeightVariation = n * 37 % 101, Monsters = n % 2 * 50, Items = n % 2 * 50, Clearance = 48 + n % 4 * 32
			};
			string name = "overhaul" + n;
			runs++;
			try
			{
				TextureSwaps swaps = Overhaul.Swaps(new[] { input }, set);
				if(swaps.Walls.ContainsKey("SW1EXIT")) Fail(name, "switch texture replaced");
				if((set.Theme == "Match sector") != (swaps.Walls.Count == 0)) Fail(name, "wrong wall swaps");
				Plan plan = Overhaul.Generate(input, set, swaps);
				if(Fingerprint(plan) != Fingerprint(Overhaul.Generate(input, set, swaps))) Fail(name, "not deterministic");
				if(plan.Lines.Count > 0)
				{
					Validate(name, input, plan);
					if(plan.Sectors.Count > 1) detailed++;
				}
				else blocked++;
				if(n < 24)
					using(Bitmap b = PreviewRenderer.Render(input, plan, 800, 800))
						b.Save(Path.Combine(outdir, name + ".png"), ImageFormat.Png);

				input.RetextureOnly = true;
				Plan untouched = Overhaul.Generate(input, set, swaps);
				if(untouched.Lines.Count != 0 || untouched.Sectors.Count != 1 || untouched.Things.Count != 0) Fail(name, "geometry added to a sector that must be left alone");
				input.RetextureOnly = false;
			}
			catch(Exception e)
			{
				Fail(name, e.ToString());
			}
		}
		Console.WriteLine("overhaul: detail added to {0} of {1} sectors, {2} without geometry", detailed, inputs.Count, blocked);
		for(int n = 0; n < fuzzcount; n++)
		{
			RegionInput input = Fuzz.Make(n);
			ChunkSettings set = new ChunkSettings
			{
				Style = (ChunkStyle)(n / 3 % 6), Water = n % 3, Seed = n, Theme = Theme.Names[n % Theme.Names.Length], Detail = n % 3,
				HeightVariation = n * 37 % 101, Density = n * 53 % 101, Liquid = n * 71 % 101,
				Monsters = n * 13 % 101, Items = n * 29 % 101, Decorations = n * 43 % 101,
				MonsterTier = 1 + n % 9, OpenSky = n % 5 == 0, Doors = n % 2 == 0, Clearance = 48 + n % 10 * 32
			};
			string name = "fuzz" + n + "_" + set.Style;
			runs++;
			try
			{
				Stopwatch one = Stopwatch.StartNew();
				Plan plan = Generator.Generate(input, set);
				if(one.Elapsed.TotalSeconds > 5) Console.WriteLine("slow: " + name + " " + one.Elapsed.TotalSeconds);
				int before = failures;
				Validate(name, input, plan);
				if(!plan.Connected)
				{
					if(Generator.OutlineConnected(input)) unconnected.Add(name);
					else narrow++;
				}
				if(failures != before)
					using(Bitmap b = PreviewRenderer.Render(input, plan, 800, 800))
						b.Save(Path.Combine(outdir, name + ".png"), ImageFormat.Png);
			}
			catch(Exception e)
			{
				Fail(name, e.ToString());
			}
		}

		Console.WriteLine("{0} runs, {1} failures, {2} not fully connected (plus {3} with outlines too narrow to walk), {4:0.0}s",
			runs, failures, unconnected.Count, narrow, watch.Elapsed.TotalSeconds);
		foreach(string s in unconnected) Console.WriteLine("  unconnected: " + s);
		return failures == 0 ? 0 : 1;
	}

	private static string Fingerprint(Plan p)
	{
		return p.Vertices.Count + "/" + p.Lines.Count + "/" + p.Sectors.Count + "/" + p.Things.Count + "/" +
			p.Vertices.Sum(v => v.X * 3 + v.Y) + "/" + p.Things.Sum(t => t.Position.X + t.Type);
	}

	private static void Fail(string name, string message)
	{
		failures++;
		if(failures <= 40) Console.WriteLine("FAIL " + name + ": " + message);
	}

	private static void Validate(string name, RegionInput input, Plan plan)
	{
		// Every sector must be a closed shape: as many edges leave each vertex as arrive
		Dictionary<long, int> balance = new Dictionary<long, int>();
		Action<int, int, int> count = (sector, vertex, delta) =>
		{
			long key = ((long)sector << 32) | (uint)vertex;
			int v;
			balance.TryGetValue(key, out v);
			balance[key] = v + delta;
		};

		HashSet<long> pairs = new HashSet<long>();
		foreach(PlanLine l in plan.Lines)
		{
			if(l.V1 == l.V2) Fail(name, "zero length line");
			if(!pairs.Add(Triangulator.EdgeKey(l.V1, l.V2))) Fail(name, "duplicate line");
			if(l.SourceId < 0 && l.Front == Plan.NoSector) Fail(name, "new line without a front sector");
			foreach(int s in new[] { l.Front, l.Back })
				if(s >= plan.Sectors.Count) Fail(name, "bad sector index");
			if(l.Front >= 0) { count(l.Front, l.V1, 1); count(l.Front, l.V2, -1); }
			if(l.Back >= 0) { count(l.Back, l.V2, 1); count(l.Back, l.V1, -1); }
		}
		// The original sector also owns parts of the outline not listed as changed; all pieces are listed, so it must close too
		foreach(KeyValuePair<long, int> b in balance)
			if(b.Value != 0) { Fail(name, "sector " + (b.Key >> 32) + " is not closed at " + plan.Vertices[(int)b.Key]); break; }

		// Lines must not cross
		for(int i = 0; i < plan.Lines.Count; i++)
		{
			PlanLine a = plan.Lines[i];
			Pt a1 = plan.Vertices[a.V1], a2 = plan.Vertices[a.V2];
			for(int j = i + 1; j < plan.Lines.Count; j++)
			{
				PlanLine b = plan.Lines[j];
				Pt b1 = plan.Vertices[b.V1], b2 = plan.Vertices[b.V2];
				if(Math.Max(b1.X, b2.X) < Math.Min(a1.X, a2.X) || Math.Min(b1.X, b2.X) > Math.Max(a1.X, a2.X)) continue;
				if(Pt.SegmentsCross(a1, a2, b1, b2) && !(a.SourceId >= 0 && b.SourceId >= 0)) { Fail(name, "lines cross near " + a1); j = i = plan.Lines.Count; }
			}
		}

		// The pieces of each boundary line must add up to the whole line
		for(int e = 0; e < input.Edges.Count; e++)
		{
			RegionEdge edge = input.Edges[e];
			double total = 0;
			foreach(PlanLine l in plan.Lines.Where(x => x.SourceId == edge.SourceId))
			{
				Pt p = plan.Vertices[l.V1], q = plan.Vertices[l.V2];
				total += Pt.Distance(p, q);
				if(Pt.SegmentDistance(p, edge.A, edge.B) > 1.0 || Pt.SegmentDistance(q, edge.A, edge.B) > 1.0) Fail(name, "boundary piece strays from its line");
				Pt d = edge.B - edge.A, pd = q - p;
				if(d.X * pd.X + d.Y * pd.Y <= 0) Fail(name, "boundary piece reversed");
				if(edge.Kind != EdgeKind.Wall && l.Front != 0) Fail(name, edge.Kind + " line no longer faces the original sector");
			}
			if(Math.Abs(total - Pt.Distance(edge.A, edge.B)) > 1.5) Fail(name, "boundary line " + e + " covered " + total + " of " + Pt.Distance(edge.A, edge.B));
		}

		foreach(PlanLine l in plan.Lines)
		{
			if(l.SourceId >= 0 || l.Front < 0) continue;
			SectorSpec f = plan.Sectors[l.Front];
			if(l.Back < 0) { if(l.FrontSide.Middle == "-") Fail(name, "one-sided line without texture"); continue; }
			SectorSpec b = plan.Sectors[l.Back];
			if(f.Floor < b.Floor && l.FrontSide.Lower == "-") Fail(name, "missing front lower texture");
			if(b.Floor < f.Floor && l.BackSide.Lower == "-") Fail(name, "missing back lower texture");
			if(!(f.CeilingTexture == "F_SKY1" && b.CeilingTexture == "F_SKY1"))
			{
				if(f.Ceiling > b.Ceiling && l.FrontSide.Upper == "-") Fail(name, "missing front upper texture");
				if(b.Ceiling > f.Ceiling && l.BackSide.Upper == "-") Fail(name, "missing back upper texture");
			}
			if(f.IsDoor) Fail(name, "door line faces the wrong way");
		}

		foreach(SectorSpec s in plan.Sectors)
			if(!s.IsDoor && s.Ceiling < s.Floor) Fail(name, "ceiling below floor");

		foreach(PlanThing t in plan.Things)
		{
			if(!plan.Faces.Any(f => InFace(f, t.Position))) Fail(name, "thing outside the floor at " + t.Position);
			foreach(PlanLine l in plan.Lines)
				if((l.SourceId < 0 && l.Back < 0) && Pt.SegmentDistance(t.Position, plan.Vertices[l.V1], plan.Vertices[l.V2]) < t.Radius)
					{ Fail(name, "thing stuck in a wall at " + t.Position); break; }
		}

		foreach(PlanThing t in plan.Things.Where(x => x.IsMonster))
			if(input.PlayerStarts.Any(s => Pt.Distance(s, t.Position) < 448)) Fail(name, "monster beside a player start");

		// Features that were asked for should be able to appear
		// Sector count must fit the classic map formats comfortably
		if(plan.Sectors.Count > 3000 || plan.Lines.Count > 20000) Fail(name, "too large: " + plan.Sectors.Count + " sectors, " + plan.Lines.Count + " lines");
	}

	private static bool InFace(Face f, Pt p)
	{
		return Pt.Orient(f.A, f.B, p) >= -0.5 && Pt.Orient(f.B, f.C, p) >= -0.5 && Pt.Orient(f.C, f.A, p) >= -0.5;
	}
}
