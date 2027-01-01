using System;
using System.Collections.Generic;

// Monster mix and supply balancing follow the ideas in OBLIGE 7.70
// (scripts/monster.lua and item.lua) by Andrew Apted, GPL version 2 or later.

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	internal class Populator
	{
		private const double SafeDistance = 448; // no monsters this close to a player start

		private readonly Layout map;
		private readonly MeshResult mesh;
		private readonly ChunkSettings set;
		private readonly Theme theme;
		private readonly Rng rng;
		private readonly List<Face> floor = new List<Face>();
		private readonly List<double> cumulative = new List<double>();
		private double area;

		public Populator(Layout map, MeshResult mesh, ChunkSettings set, Theme theme, Rng rng)
		{
			this.map = map; this.mesh = mesh; this.set = set; this.theme = theme; this.rng = rng;

			foreach(Face f in mesh.Faces)
			{
				SectorSpec s = mesh.Plan.Sectors[f.Sector];
				if(s.IsDoor || s.Water || s.NoThings || s.Special != 0 || s.Ceiling - s.Floor < 56) continue;
				area += f.Area;
				floor.Add(f);
				cumulative.Add(area);
			}
		}

		public void Populate()
		{
			if(floor.Count == 0) return;
			Centerpieces();
			Decorate();
			Hang();
			int health = Monsters();
			Items(health);
		}

		// A random spot where a thing of this size fits
		private bool FindSpot(double radius, int height, double awayfromdoors, out Pt spot, double nearwall = 0, double awayfromstarts = 0)
		{
			spot = new Pt();
			for(int attempt = 0; attempt < 120; attempt++)
			{
				double at = rng.NextDouble() * area;
				int index = cumulative.BinarySearch(at);
				if(index < 0) index = Math.Min(floor.Count - 1, ~index);
				Face f = floor[index];

				double u = rng.NextDouble(), v = rng.NextDouble();
				if(u + v > 1) { u = 1 - u; v = 1 - v; }
				Pt p = f.A + (f.B - f.A) * u + (f.C - f.A) * v;
				p = new Pt(Math.Round(p.X / 8) * 8, Math.Round(p.Y / 8) * 8);

				SectorSpec sector = mesh.Plan.Sectors[f.Sector];
				if(sector.Ceiling - sector.Floor < height) continue;
				if(awayfromstarts > 0 && NearStart(p, awayfromstarts)) continue;
				if(Fits(p, radius, awayfromdoors, nearwall)) { spot = p; return true; }
			}
			return false;
		}

		private bool NearStart(Pt p, double distance)
		{
			foreach(Pt start in map.Input.PlayerStarts)
				if(Pt.Distance(p, start) < distance) return true;
			return false;
		}

		private bool Fits(Pt p, double radius, double awayfromdoors, double nearwall)
		{
			double wall = double.MaxValue;
			foreach(PlanLine l in mesh.Plan.Lines)
			{
				if(l.SourceId >= 0) continue;
				double d = Pt.SegmentDistance(p, mesh.Plan.Vertices[l.V1], mesh.Plan.Vertices[l.V2]);
				if(d < radius + 2) return false;
				if(l.Back == Plan.NoSector) wall = Math.Min(wall, d);
			}
			foreach(RegionEdge e in map.Input.Edges)
			{
				double d = Pt.SegmentDistance(p, e.A, e.B);
				if(d < radius + 4) return false;
				if(e.Kind == EdgeKind.Wall) wall = Math.Min(wall, d);
				else if((e.Kind == EdgeKind.Door || e.Kind == EdgeKind.Passage) && d < awayfromdoors) return false;
			}
			if(nearwall > 0 && wall > nearwall) return false;

			// Rounding may have nudged the point out of bounds
			if(!map.Contains(p)) return false;

			foreach(Obstacle o in map.Input.Obstacles)
				if(Pt.Distance(p, o.Position) < o.Radius + radius + 8) return false;
			foreach(PlanThing t in mesh.Plan.Things)
				if(Pt.Distance(p, t.Position) < t.Radius + radius + 8) return false;
			return true;
		}

		private void Add(int type, Pt p, double radius, int angle = 0)
		{
			mesh.Plan.Things.Add(new PlanThing { Type = type, Position = p, Radius = radius, Angle = angle });
		}

		private void Decorate()
		{
			if(set.Decorations <= 0) return;
			bool outdoors = set.Style == ChunkStyle.Terrain;
			int[] types = outdoors ? theme.Nature : theme.Lamps;
			int count = (int)Math.Round(area / 180000.0 * set.Decorations / 40.0);
			int type = rng.Pick(types);

			if(theme.Groves && (outdoors || set.OpenSky))
			{
				Groves(types);
				return;
			}

			for(int i = 0; i < count; i++)
			{
				Pt p;
				// Lamps and torches stand against walls, plants go anywhere
				if(FindSpot(20, 96, 96, out p, outdoors ? 0 : 40)) Add(type, p, 16);
			}

			if(!theme.NoBarrels && !set.NoBarrels && !outdoors)
			{
				for(int i = 0; i < count / 2; i++)
				{
					Pt p;
					if(FindSpot(14, 56, 160, out p, 48)) Add(2035, p, 10); // barrel
				}
			}
		}

		// Stands each altar's object in the middle of its top step
		private void Centerpieces()
		{
			for(int s = 1; s < mesh.Plan.Sectors.Count; s++)
			{
				int type = mesh.Plan.Sectors[s].Centerpiece;
				if(type == 0) continue;

				double x = 0, y = 0, total = 0;
				foreach(Face f in floor)
				{
					if(f.Sector != s) continue;
					x += f.Centroid.X * f.Area; y += f.Centroid.Y * f.Area; total += f.Area;
				}
				if(total <= 0) continue;

				Pt p = new Pt(Math.Round(x / total), Math.Round(y / total));
				if(Fits(p, 16, 0, 0)) Add(type, p, 16);
			}
		}

		// Things that hang from the ceiling, indoors only
		private void Hang()
		{
			if(theme.Hanging == null || set.Decorations <= 0) return;
			int count = (int)Math.Round(area / 520000.0 * set.Decorations / 40.0);
			for(int i = 0; i < count; i++)
			{
				Pt p;
				if(!FindSpot(20, 128, 128, out p, 64)) continue;
				bool indoors = true;
				foreach(Face f in floor)
					if(f.Contains(p)) { indoors = mesh.Plan.Sectors[f.Sector].CeilingTexture != "F_SKY1"; break; }
				if(indoors) Add(rng.Pick(theme.Hanging), p, 16);
			}
		}

		// Clumps of trees. Trunks are kept far enough from each other and from walls to walk between.
		private void Groves(int[] types)
		{
			int groves = Math.Max(1, (int)Math.Round(area / 450000.0 * set.Decorations / 40.0));
			for(int i = 0; i < groves; i++)
			{
				Pt center;
				if(!FindSpot(16, 112, 192, out center, 0, 192)) continue;

				int trees = rng.Range(4, 9), planted = 0;
				for(int attempt = 0; attempt < 60 && planted < trees; attempt++)
				{
					double angle = rng.NextDouble() * Math.PI * 2, distance = rng.NextDouble() * 224;
					Pt p = new Pt(Math.Round((center.X + Math.Cos(angle) * distance) / 8) * 8, Math.Round((center.Y + Math.Sin(angle) * distance) / 8) * 8);
					int type = rng.Pick(types);
					double radius = type == 54 ? 32 : 16;
					if(!RoomToGrow(p, radius)) continue;
					Add(type, p, radius);
					planted++;
				}
			}
		}

		private bool RoomToGrow(Pt p, double radius)
		{
			const double Gap = 40; // a player is 32 wide
			if(!Fits(p, radius, 160, 0) || NearStart(p, 160)) return false;

			bool tall = false;
			foreach(Face f in floor)
				if(f.Contains(p)) { tall = mesh.Plan.Sectors[f.Sector].Ceiling - mesh.Plan.Sectors[f.Sector].Floor >= 112; break; }
			if(!tall) return false;

			foreach(PlanLine l in mesh.Plan.Lines)
				if(l.SourceId < 0 && l.Back == Plan.NoSector && Pt.SegmentDistance(p, mesh.Plan.Vertices[l.V1], mesh.Plan.Vertices[l.V2]) < radius + Gap) return false;
			foreach(RegionEdge e in map.Input.Edges)
				if(Pt.SegmentDistance(p, e.A, e.B) < radius + Gap) return false;
			foreach(PlanThing t in mesh.Plan.Things)
				if(Pt.Distance(p, t.Position) < t.Radius + radius + Gap) return false;
			foreach(Obstacle o in map.Input.Obstacles)
				if(Pt.Distance(p, o.Position) < o.Radius + radius + Gap) return false;
			return true;
		}

		private int Monsters()
		{
			if(set.Monsters <= 0) return 0;

			double budget = area / 90000.0 * set.Monsters / 40.0;
			if(budget > 0 && budget < 1 && area > 40000) budget = 1;

			List<MonsterInfo> allowed = new List<MonsterInfo>();
			double total = 0;
			foreach(MonsterInfo m in MonsterInfo.All)
			{
				if(m.Level > set.MonsterTier + 0.001) continue;
				allowed.Add(m);
				total += m.Prob;
			}
			if(allowed.Count == 0) return 0;

			int health = 0, placed = 0, failures = 0;
			while(budget >= 0.5 && placed < 300 && failures < 20)
			{
				double roll = rng.NextDouble() * total;
				MonsterInfo kind = allowed[0];
				foreach(MonsterInfo m in allowed)
				{
					kind = m;
					roll -= m.Prob;
					if(roll <= 0) break;
				}

				// Monsters of one kind tend to come in groups, dense kinds in bigger ones
				int group = Math.Max(1, (int)Math.Round(kind.Density * rng.Range(1, 3)));
				for(int g = 0; g < group && budget >= 0.5; g++)
				{
					Pt p;
					if(!FindSpot(kind.Radius, kind.Height, 192, out p, 0, SafeDistance)) { failures++; break; }

					PlanThing thing = new PlanThing
					{
						Type = kind.Type, Position = p, Radius = kind.Radius, Angle = FaceEntrance(p), IsMonster = true,
						Medium = placed % 4 != 3,
						Easy = placed % 2 == 0
					};
					mesh.Plan.Things.Add(thing);
					health += kind.Health;
					placed++;
					budget -= 1.0 / Math.Max(0.3, kind.Density) * (kind.Health > 450 ? 2 : 1);
				}
			}
			return health;
		}

		private int FaceEntrance(Pt p)
		{
			double best = double.MaxValue;
			Pt target = p;
			foreach(RegionEdge e in map.Input.Edges)
			{
				if(e.Kind != EdgeKind.Passage && e.Kind != EdgeKind.Door) continue;
				Pt mid = e.A + (e.B - e.A) * 0.5;
				double d = Pt.Distance(p, mid);
				if(d < best) { best = d; target = mid; }
			}
			if(best == double.MaxValue) return rng.Next(8) * 45;
			double angle = Math.Atan2(target.Y - p.Y, target.X - p.X) * 180 / Math.PI;
			return ((int)Math.Round(angle / 45.0) * 45 + 360) % 360;
		}

		private void Items(int monsterhealth)
		{
			if(set.Items <= 0) return;
			double generosity = set.Items / 40.0;

			// Ammunition roughly in proportion to what needs killing
			double ammo = monsterhealth * 0.85 * generosity;
			while(ammo > 0)
			{
				int type;
				if(ammo > 1400) { type = 2049; ammo -= 1200; }        // box of shells
				else if(set.MonsterTier >= 5 && ammo > 700) { type = 2046; ammo -= 700; } // box of rockets
				else if(ammo > 500) { type = 2048; ammo -= 500; }     // box of bullets
				else if(rng.Chance(65)) { type = 2008; ammo -= 280; } // shells
				else { type = 2007; ammo -= 100; }                    // clip
				if(!Place(type)) break;
			}

			int heals = (int)Math.Round(monsterhealth / 600.0 * generosity);
			for(int i = 0; i < heals; i++)
				if(!Place(rng.Chance(45) ? 2012 : 2011)) break;

			if(monsterhealth > 400)
			{
				int weapon = set.MonsterTier < 3 ? 2001 : (set.MonsterTier < 6 ? (rng.Chance(50) ? 82 : 2002) : 2003);
				Place(weapon);
			}
			if(monsterhealth > 1200) Place(set.MonsterTier >= 6 ? 2019 : 2018); // armor

			int bonuses = (int)Math.Round(area / 300000.0 * generosity);
			for(int i = 0; i < bonuses; i++)
				if(!Place(rng.Chance(60) ? 2014 : 2015)) break;
		}

		private bool Place(int type)
		{
			Pt p;
			if(!FindSpot(20, 56, 64, out p)) return false;
			Add(type, p, 16);
			return true;
		}
	}
}
