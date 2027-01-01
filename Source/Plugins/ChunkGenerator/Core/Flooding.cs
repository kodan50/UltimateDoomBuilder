using System;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Puts water over a finished plan: ankle to waist deep, or right up to the ceiling.</summary>
	public static class Flooding
	{
		public const int Dry = 0, Wading = 1, Underwater = 2;
		private const int Blue = 0x66AADD, Murk = 0x001C30;

		public static void Apply(Plan plan, RegionInput input, ChunkSettings set)
		{
			if(set.Water == Dry) return;
			int surface = set.Water == Wading ? input.Floor + 32 : input.Ceiling - 2;

			foreach(SectorSpec s in plan.Sectors)
			{
				if(s.IsDoor || s.Water) continue;
				int level = Math.Min(surface, s.Ceiling - 2);
				if(level <= s.Floor) continue;

				s.Water = true;
				s.WaterSurface = level;
				if(set.Water == Underwater)
				{
					s.Tint = Blue;
					s.Fade = Murk;
				}
				if(!set.SwimmableWater) s.FloorTexture = "FWATER1";
			}

			if(!set.SwimmableWater)
				plan.Warnings.Add("Water you can swim in needs a UDMF map, so the floors only look wet.");
			else if(set.Water == Underwater)
				AddSuits(plan, input);
		}

		// A few radiation suits, far apart: GZDoom does not let you drown while wearing one
		private static void AddSuits(Plan plan, RegionInput input)
		{
			int placed = 0;
			Pt last = new Pt(1e9, 1e9);
			for(int i = 0; i < plan.Faces.Count && placed < 4; i++)
			{
				Face f = plan.Faces[i];
				if(f.Area < 1500 || plan.Sectors[f.Sector].IsDoor || Pt.Distance(f.Centroid, last) < 768) continue;

				// Not against a wall or a step
				bool clear = true;
				foreach(PlanLine l in plan.Lines)
					if(Pt.SegmentDistance(f.Centroid, plan.Vertices[l.V1], plan.Vertices[l.V2]) < 28) clear = false;
				foreach(RegionEdge e in input.Edges)
					if(Pt.SegmentDistance(f.Centroid, e.A, e.B) < 28) clear = false;
				foreach(PlanThing t in plan.Things)
					if(Pt.Distance(t.Position, f.Centroid) < t.Radius + 40) clear = false;
				if(!clear) continue;

				last = f.Centroid;
				plan.Things.Add(new PlanThing { Position = last, Type = 2025, Radius = 20 });
				placed++;
			}
		}
	}
}
