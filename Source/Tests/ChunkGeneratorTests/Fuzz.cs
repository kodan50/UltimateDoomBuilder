using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.ChunkGenerator;

/// <summary>Random sector outlines of the awkward kinds that turn up in real maps.</summary>
internal static class Fuzz
{
	public static RegionInput Make(int number)
	{
		Random random = new Random(number);
		RegionInput input = new RegionInput();
		List<Pt> outline;

		switch(number % 3)
		{
			case 0: outline = Star(random); break;
			case 1: outline = Rectilinear(random); break;
			default: outline = Curved(random); break;
		}

		AddLoop(input, outline, random);

		// Some get a pillar or a platform in the middle
		if(number % 4 == 0 && number % 3 != 0)
		{
			Pt centre = Centre(outline);
			int size = 16 + random.Next(8) * 8;
			List<Pt> hole = new List<Pt> // the other way round, so the sector is outside it
			{
				new Pt(centre.X - size, centre.Y - size), new Pt(centre.X + size, centre.Y - size),
				new Pt(centre.X + size, centre.Y + size), new Pt(centre.X - size, centre.Y + size)
			};
			bool fits = true;
			foreach(Pt p in hole)
				foreach(RegionEdge e in input.Edges)
					if(Pt.SegmentDistance(p, e.A, e.B) < 16) fits = false;
			for(int i = 0; i < 4; i++)
				foreach(RegionEdge e in input.Edges)
					if(Pt.SegmentsCross(hole[i], hole[(i + 1) % 4], e.A, e.B)) fits = false;
			Layout probe = new Layout(input, 64, 0);
			foreach(Pt p in hole) if(!probe.Contains(p)) fits = false;
			if(fits) AddLoop(input, hole, random);
		}

		input.Floor = random.Next(-4, 5) * 32;
		input.Ceiling = input.Floor + 72 + random.Next(0, 30) * 8;
		if(number % 7 == 0) input.CeilingTexture = "F_SKY1";
		return input;
	}

	private static Pt Centre(List<Pt> points)
	{
		double x = 0, y = 0;
		foreach(Pt p in points) { x += p.X; y += p.Y; }
		return new Pt(Math.Round(x / points.Count), Math.Round(y / points.Count));
	}

	private static void AddLoop(RegionInput input, List<Pt> p, Random random)
	{
		for(int i = 0; i < p.Count; i++)
		{
			Pt a = p[i], b = p[(i + 1) % p.Count];
			EdgeKind kind = EdgeKind.Wall;
			double length = Pt.Distance(a, b);
			int roll = random.Next(100);
			if(length >= 64 && roll < 12) kind = EdgeKind.Passage;
			else if(length >= 64 && roll < 17) kind = EdgeKind.Door;
			else if(roll < 22) kind = EdgeKind.Window;
			else if(roll < 24) kind = EdgeKind.Special;
			input.Edges.Add(new RegionEdge(a, b, kind, input.Edges.Count));
		}
	}

	// Clockwise points around a centre at irregular distances: lots of odd angles
	private static List<Pt> Star(Random random)
	{
		int count = 5 + random.Next(12);
		double radius = 200 + random.Next(900);
		List<Pt> result = new List<Pt>();
		for(int i = 0; i < count; i++)
		{
			double angle = -(i + random.NextDouble() * 0.6) / count * Math.PI * 2;
			double r = radius * (0.45 + random.NextDouble() * 0.55);
			result.Add(new Pt(Math.Round(Math.Cos(angle) * r), Math.Round(Math.Sin(angle) * r)));
		}
		return result;
	}

	// A skyline shape on an 8 unit grid, with small notches
	private static List<Pt> Rectilinear(Random random)
	{
		List<Pt> result = new List<Pt> { new Pt(0, 0) };
		int x = 0;
		int columns = 2 + random.Next(7);
		for(int i = 0; i < columns; i++)
		{
			int width = (1 + random.Next(32)) * 8;
			int height = (4 + random.Next(100)) * 8;
			if(random.Next(5) == 0) width = 8;
			if(result[result.Count - 1].Y != height) result.Add(new Pt(x, height));
			else result.RemoveAt(result.Count - 1);
			x += width;
			result.Add(new Pt(x, height));
		}
		result.Add(new Pt(x, 0));
		return result;
	}

	// A rounded room made of many short lines
	private static List<Pt> Curved(Random random)
	{
		int count = 24 + random.Next(48);
		double rx = 150 + random.Next(800), ry = 150 + random.Next(800);
		int ox = random.Next(-5000, 5000), oy = random.Next(-5000, 5000);
		List<Pt> result = new List<Pt>();
		for(int i = 0; i < count; i++)
		{
			double angle = -(double)i / count * Math.PI * 2;
			Pt p = new Pt(ox + Math.Round(Math.Cos(angle) * rx), oy + Math.Round(Math.Sin(angle) * ry));
			if(result.Count == 0 || Pt.Distance(result[result.Count - 1], p) >= 2) result.Add(p);
		}
		return result;
	}
}
