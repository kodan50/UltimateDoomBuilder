using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.Config;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>A selected sector together with the description of it that the generator works from.</summary>
	internal class SectorRegion
	{
		public Sector Sector;
		public RegionInput Input = new RegionInput();
		public List<Sidedef> Sides = new List<Sidedef>(); // indexed by RegionEdge.SourceId
	}

	internal static class MapReader
	{
		public static SectorRegion Read(Sector sector, bool overhaul = false)
		{
			SectorRegion region = new SectorRegion { Sector = sector };
			RegionInput input = region.Input;

			input.Floor = sector.FloorHeight;
			input.Ceiling = sector.CeilHeight;
			input.Light = sector.Brightness;
			input.FloorTexture = sector.FloorTexture;
			input.CeilingTexture = sector.CeilTexture;

			input.KeepFloor = sector.Effect != 0;
			input.RetextureOnly = sector.Tag != 0 || sector.Effect != 0 || sector.CeilHeight - sector.FloorHeight < 56;

			if(!overhaul && sector.CeilHeight - sector.FloorHeight < 56)
				throw new InvalidOperationException("Sector " + sector.Index + " is less than 56 units high. Raise its ceiling first.");

			Dictionary<string, double> walltextures = new Dictionary<string, double>();
			Dictionary<Vertex, int> balance = new Dictionary<Vertex, int>();

			foreach(Sidedef side in sector.Sidedefs)
			{
				Linedef line = side.Line;
				if(side.Other != null && side.Other.Sector == sector)
					throw new InvalidOperationException("Sector " + sector.Index + " contains self-referencing lines (linedef " + line.Index + "), which are not supported.");

				// The sector is on the right of the front side of a line, and on the left of its back
				Vertex a = side.IsFront ? line.Start : line.End;
				Vertex b = side.IsFront ? line.End : line.Start;

				int count;
				balance.TryGetValue(a, out count);
				balance[a] = count + 1;
				balance.TryGetValue(b, out count);
				balance[b] = count - 1;

				input.Edges.Add(new RegionEdge(ToPt(a.Position), ToPt(b.Position), Classify(side), region.Sides.Count));
				region.Sides.Add(side);

				foreach(string seen in new[] { side.HighTexture, side.MiddleTexture, side.LowTexture })
				{
					if(seen == null || seen == "-") continue;
					double total;
					input.WallLengths.TryGetValue(seen, out total);
					input.WallLengths[seen] = total + line.Length;
				}

				string texture = side.Other == null ? side.MiddleTexture : null;
				if(texture != null && texture != "-")
				{
					double length;
					walltextures.TryGetValue(texture, out length);
					walltextures[texture] = length + line.Length;
				}
			}

			foreach(int b in balance.Values)
				if(b != 0) throw new InvalidOperationException("Sector " + sector.Index + " is not closed. Run the map analysis (F4) and fix it first.");

			// The most used wall texture of the sector sets the look for "Match sector"
			double longest = 0;
			foreach(KeyValuePair<string, double> t in walltextures)
				if(t.Value > longest) { longest = t.Value; input.WallTexture = t.Key; }

			foreach(Thing thing in General.Map.Map.Things)
			{
				bool start = (thing.Type >= 1 && thing.Type <= 4) || thing.Type == 11;
				if(start) input.PlayerStarts.Add(ToPt(thing.Position));

				thing.DetermineSector();
				if(thing.Sector != sector) continue;

				ThingTypeInfo info = General.Map.Data.GetThingInfoEx(thing.Type);
				double radius = info != null ? info.Radius : 20;
				// Leave room to move around player and deathmatch starts
				if(start) radius = 80;
				input.Obstacles.Add(new Obstacle(ToPt(thing.Position), radius));
			}

			return region;
		}

		private static Pt ToPt(Vector2D v) { return new Pt(v.x, v.y); }

		private static EdgeKind Classify(Sidedef side)
		{
			Linedef line = side.Line;
			bool special = line.Action != 0 || line.Tag != 0;

			if(side.Other == null) return special ? EdgeKind.Special : EdgeKind.Wall;

			Sector here = side.Sector, there = side.Other.Sector;
			if(line.IsFlagSet(General.Map.Config.ImpassableFlag)) return EdgeKind.Window;

			int opening = Math.Min(here.CeilHeight, there.CeilHeight) - Math.Max(here.FloorHeight, there.FloorHeight);
			// A closed or nearly closed neighbour is a door, and so is anything you operate
			if(there.CeilHeight - there.FloorHeight < 56 || special) return EdgeKind.Door;
			if(opening < 56 || there.FloorHeight - here.FloorHeight > Layout.MaxStep) return EdgeKind.Window;
			return EdgeKind.Passage;
		}
	}
}
