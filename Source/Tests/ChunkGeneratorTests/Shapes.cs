using System.Collections.Generic;
using CodeImp.DoomBuilder.ChunkGenerator;

internal static class Shapes
{
	// Points are listed clockwise, so that the sector is on the right of every line.
	// A letter after a point gives the kind of the line starting there.
	private static void Loop(RegionInput input, string points)
	{
		List<Pt> p = new List<Pt>();
		List<EdgeKind> kinds = new List<EdgeKind>();
		foreach(string item in points.Split(' '))
		{
			char last = item[item.Length - 1];
			EdgeKind kind = EdgeKind.Wall;
			string xy = item;
			if(char.IsLetter(last))
			{
				kind = last == 'p' ? EdgeKind.Passage : (last == 'd' ? EdgeKind.Door : (last == 'w' ? EdgeKind.Window : EdgeKind.Special));
				xy = item.Substring(0, item.Length - 1);
			}
			string[] s = xy.Split(',');
			p.Add(new Pt(double.Parse(s[0]), double.Parse(s[1])));
			kinds.Add(kind);
		}
		for(int i = 0; i < p.Count; i++)
			input.Edges.Add(new RegionEdge(p[i], p[(i + 1) % p.Count], kinds[i], input.Edges.Count));
	}

	private static RegionInput Make(params string[] loops)
	{
		RegionInput input = new RegionInput();
		foreach(string loop in loops) Loop(input, loop);
		return input;
	}

	public static Dictionary<string, RegionInput> All()
	{
		Dictionary<string, RegionInput> result = new Dictionary<string, RegionInput>();

		result["hall"] = Make("0,0 0,448 0,576p 0,1024 1024,1024 1024,576d 1024,448 1024,0");
		result["large"] = Make("0,0 0,896p 0,1088 0,2048 1024,2048p 1216,2048 3072,2048 3072,1024w 3072,768 3072,0 1600,0d 1472,0");
		result["lshape"] = Make("0,0 0,1536 512,1536p 768,1536 896,1536 896,768 1792,768 1792,512p 1792,256 1792,0");
		result["pillar"] = Make("0,0 0,1280 1280,1280 1280,704p 1280,576 1280,0 704,0p 576,0",
			"512,512 768,512 768,768 512,768");
		result["diagonal"] = Make("256,0 0,384 0,900p 85,1028 300,1350 1100,1500d 1228,1476 1700,1100 1500,300 900,37");
		result["offgrid"] = Make("13,7 13,1001 517,1001p 645,1001 1203,1001 1203,7 700,7p 572,7");
		result["small"] = Make("0,0 0,384 384,384 384,256p 384,128 384,0");
		result["tiny"] = Make("0,0 0,160p 0,224 0,256 256,256 256,0");
		result["corridor"] = Make("0,0 0,192p 2048,192 2048,0p");
		result["sealed"] = Make("0,0 0,1024 1024,1024 1024,0");
		result["comb"] = Make("0,0 0,1024 256,1024p 384,1024 384,384 640,384 640,1024 768,1024p 896,1024 1152,1024 1152,0 640,0d 512,0");
		result["special"] = Make("0,0 0,960 448,960s 512,960 960,960 960,544p 960,416 960,0 544,0w 416,0");

		result["special"].Obstacles.Add(new Obstacle(new Pt(200, 200), 16));
		result["hall"].Obstacles.Add(new Obstacle(new Pt(512, 512), 20));
		result["large"].PlayerStarts.Add(new Pt(1536, 1024));
		result["corridor"].PlayerStarts.Add(new Pt(-64, 96));
		return result;
	}
}
