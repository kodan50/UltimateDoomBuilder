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
			foreach(ChunkStyle style in new[] { ChunkStyle.Cave, ChunkStyle.Terrain, ChunkStyle.Rooms })
			{
				for(int seed = 1; seed <= seeds; seed++)
				{
					ChunkSettings set = new ChunkSettings { Style = style, Seed = seed, Theme = Theme.Names[seed % 4], Detail = seed % 3 == 0 ? 2 : (seed % 5 == 0 ? 0 : 1) };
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

		// The texture WAD keeps earlier textures, and will not overwrite a WAD holding anything else
		string wad = Path.Combine(args.Length > 0 ? args[0] : ".", "textures.wad");
		File.Delete(wad);
		TextureWad.Add(wad, new Dictionary<string, byte[]> { { "CGAAAAAA", new byte[] { 1, 2, 3 } } });
		TextureWad.Add(wad, new Dictionary<string, byte[]> { { "CGBBBBBB", new byte[] { 4 } } });
		Dictionary<string, byte[]> read = TextureWad.Read(wad);
		runs++;
		if(read.Count != 2 || read["CGAAAAAA"].Length != 3) Fail("texture wad", "textures lost");

		int fuzzcount = args.Length > 2 ? int.Parse(args[2]) : 600;
		for(int n = 0; n < fuzzcount; n++)
		{
			RegionInput input = Fuzz.Make(n);
			ChunkSettings set = new ChunkSettings
			{
				Style = (ChunkStyle)(n / 3 % 3), Seed = n, Theme = Theme.Names[n % 4], Detail = n % 3,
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
