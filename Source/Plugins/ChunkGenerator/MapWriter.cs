using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Adds a generated plan to the open map. The caller looks after undo.</summary>
	internal class MapWriter
	{
		private readonly SectorRegion region;
		private readonly Plan plan;
		private readonly MapSet map;
		private readonly Sector[] sectors;
		private readonly Dictionary<long, Vertex> vertices = new Dictionary<long, Vertex>();
		private readonly List<Vertex> maybeunused = new List<Vertex>();

		public readonly List<Sector> NewSectors = new List<Sector>();

		private MapWriter(SectorRegion region, Plan plan)
		{
			this.region = region;
			this.plan = plan;
			map = General.Map.Map;
			sectors = new Sector[plan.Sectors.Count];
		}

		/// <summary>Returns a message when the plans would overrun the limits of the map format, or null.</summary>
		public static string CheckLimits(IList<Plan> plans)
		{
			int lines = 0, vertexcount = 0, sectorcount = 0, things = 0;
			foreach(Plan p in plans)
			{
				lines += p.Lines.Count;
				vertexcount += p.Vertices.Count;
				sectorcount += p.Sectors.Count;
				things += p.Things.Count;
			}

			// Binary map formats store these as 16-bit numbers. UDMF has no practical limit, and
			// anything tighter is caught when the map refuses to create an element.
			if(General.Map.UDMF) return null;
			MapSet map = General.Map.Map;
			if(map.Linedefs.Count + lines > ushort.MaxValue) return "linedefs";
			if(map.Sidedefs.Count + lines * 2L > ushort.MaxValue) return "sidedefs";
			if(map.Vertices.Count + vertexcount > ushort.MaxValue) return "vertices";
			if(map.Sectors.Count + sectorcount > ushort.MaxValue) return "sectors";
			if(map.Things.Count + things > ushort.MaxValue) return "things";
			return null;
		}

		public static List<Sector> Apply(SectorRegion region, Plan plan)
		{
			MapWriter writer = new MapWriter(region, plan);
			writer.Retexture();
			writer.CreateSectors();
			writer.Tint();
			writer.RememberExistingVertices();
			writer.UpdateOutline();
			writer.CreateLines();
			writer.RemoveOrphans();
			writer.FillWater();
			writer.CreateThings();
			return writer.NewSectors;
		}

		// Gives the sector and the walls seen from inside it their new textures. This comes before
		// any line is split, so that the pieces inherit them.
		private void Retexture()
		{
			if(plan.Swaps == null) return;

			SectorSpec spec = plan.Sectors[0];
			region.Sector.SetFloorTexture(spec.FloorTexture);
			region.Sector.SetCeilTexture(spec.CeilingTexture);
			region.Sector.Brightness = spec.Light;

			Dictionary<string, string> walls = plan.Swaps.Walls;
			foreach(Sidedef side in region.Sides)
			{
				// Switches, doors and scrollers keep their looks
				if(side.Line.Action != 0 || side.Line.Tag != 0) continue;
				side.SetTextureHigh(TextureSwaps.Apply(walls, side.HighTexture));
				side.SetTextureMid(TextureSwaps.Apply(walls, side.MiddleTexture));
				side.SetTextureLow(TextureSwaps.Apply(walls, side.LowTexture));
			}
		}

		// Underwater light and fog colors, which only UDMF can hold
		private void Tint()
		{
			if(!General.Map.UDMF) return;
			for(int i = 0; i < plan.Sectors.Count; i++)
			{
				SectorSpec spec = plan.Sectors[i];
				if(spec.Tint == 0) continue;
				sectors[i].Fields.BeforeFieldsChange();
				UniFields.SetInteger(sectors[i].Fields, "lightcolor", spec.Tint, 0xFFFFFF);
				UniFields.SetInteger(sectors[i].Fields, "fadecolor", spec.Fade, 0);
			}
		}

		// Swimmable water is a 3D floor: a small sector outside the map describes the body of water,
		// and the pools are tagged to it. One serves every pool with the same surface height.
		private void FillWater()
		{
			if(!General.Map.UDMF) return;

			Dictionary<int, List<Sector>> surfaces = new Dictionary<int, List<Sector>>();
			for(int i = 0; i < plan.Sectors.Count; i++)
			{
				// The original sector keeps any tag of its own, and so stays dry
				if(!plan.Sectors[i].Water || (i == 0 && sectors[0].Tag != 0)) continue;
				List<Sector> list;
				if(!surfaces.TryGetValue(plan.Sectors[i].WaterSurface, out list)) surfaces[plan.Sectors[i].WaterSurface] = list = new List<Sector>();
				list.Add(sectors[i]);
			}

			foreach(KeyValuePair<int, List<Sector>> water in surfaces)
			{
				int tag = map.GetNewTag();
				foreach(Sector s in water.Value) s.Tag = tag;
				ControlSector(water.Key, tag);
			}
		}

		private void ControlSector(int surface, int tag)
		{
			// Beyond the right-hand edge of everything drawn so far
			double right = double.MinValue, top = double.MinValue;
			foreach(Vertex v in map.Vertices)
			{
				right = Math.Max(right, v.Position.x);
				top = Math.Max(top, v.Position.y);
			}
			double x = Math.Ceiling(right / 64) * 64 + 256, y = Math.Floor(top / 64) * 64;

			Sector control = map.CreateSector();
			if(control == null) throw new InvalidOperationException("The map has no room for more sectors.");
			control.FloorHeight = surface - 256;
			control.CeilHeight = surface;
			control.SetFloorTexture("FWATER1");
			control.SetCeilTexture("FWATER1");
			control.Brightness = 192;

			// Clockwise, so that the sector is on the front of every line
			Vertex[] corners =
			{
				map.CreateVertex(new Vector2D(x, y)), map.CreateVertex(new Vector2D(x, y + 64)),
				map.CreateVertex(new Vector2D(x + 64, y + 64)), map.CreateVertex(new Vector2D(x + 64, y))
			};
			for(int i = 0; i < 4; i++)
			{
				Linedef line = map.CreateLinedef(corners[i], corners[(i + 1) % 4]);
				Sidedef side = map.CreateSidedef(line, true, control);
				side.SetTextureMid(plan.Sectors[0].WallTexture);
				line.ApplySidedFlags();
				if(i == 0)
				{
					line.Action = 160; // Sector_Set3dFloor
					line.Args[0] = tag;
					line.Args[1] = 2;   // swimmable
					line.Args[3] = 160; // how opaque
				}
				line.UpdateCache();
			}
		}

		private static long Key(Pt p)
		{
			return ((long)Math.Round(p.X * 16) << 32) ^ (uint)(long)Math.Round(p.Y * 16);
		}

		private Vertex GetVertex(Pt p)
		{
			Vertex v;
			if(!vertices.TryGetValue(Key(p), out v))
			{
				v = map.CreateVertex(new Vector2D(p.X, p.Y));
				if(v == null) throw new InvalidOperationException("The map has no room for more vertices.");
				vertices[Key(p)] = v;
			}
			return v;
		}

		private void CreateSectors()
		{
			sectors[0] = region.Sector;
			bool zdoomspecials = General.Map.UDMF || General.Map.HEXEN;

			for(int i = 1; i < plan.Sectors.Count; i++)
			{
				SectorSpec spec = plan.Sectors[i];
				Sector s = map.CreateSector();
				if(s == null) throw new InvalidOperationException("The map has no room for more sectors.");

				s.FloorHeight = spec.Floor;
				s.CeilHeight = spec.Ceiling;
				s.SetFloorTexture(spec.FloorTexture);
				s.SetCeilTexture(spec.CeilingTexture);
				s.Brightness = spec.Light;
				// Hexen and ZDoom formats number the classic damaging sector types 64 higher
				s.Effect = spec.Special != 0 && zdoomspecials ? spec.Special + 64 : spec.Special;
				sectors[i] = s;
				NewSectors.Add(s);
			}
		}

		private void RememberExistingVertices()
		{
			foreach(Sidedef side in region.Sides)
			{
				foreach(Vertex v in new[] { side.Line.Start, side.Line.End })
					vertices[Key(new Pt(v.Position.x, v.Position.y))] = v;
			}
		}

		// Splits the existing lines where the sector beside them changes, and moves their sides over
		private void UpdateOutline()
		{
			Dictionary<int, List<PlanLine>> bysource = new Dictionary<int, List<PlanLine>>();
			foreach(PlanLine l in plan.Lines)
			{
				if(l.SourceId < 0) continue;
				List<PlanLine> list;
				if(!bysource.TryGetValue(l.SourceId, out list)) bysource[l.SourceId] = list = new List<PlanLine>();
				list.Add(l);
			}

			foreach(KeyValuePair<int, List<PlanLine>> source in bysource)
			{
				Sidedef side = region.Sides[source.Key];
				Linedef line = side.Line;
				bool front = side.IsFront;

				// Put the pieces in order from the start of the linedef to its end
				Vector2D start = line.Start.Position, direction = line.End.Position - start;
				Func<PlanLine, double> along = p =>
				{
					Pt a = plan.Vertices[p.V1], b = plan.Vertices[p.V2];
					return ((a.X + b.X) / 2 - start.x) * direction.x + ((a.Y + b.Y) / 2 - start.y) * direction.y;
				};
				List<PlanLine> pieces = source.Value;
				pieces.Sort((x, y) => along(x).CompareTo(along(y)));

				// Where does the sector change?
				List<int> owner = new List<int> { pieces[0].Front };
				List<Pt> cuts = new List<Pt>();
				for(int i = 1; i < pieces.Count; i++)
				{
					if(pieces[i].Front == owner[owner.Count - 1]) continue;
					// Plan pieces run with the sector on their right, which is backwards along the line for a back side
					cuts.Add(plan.Vertices[front ? pieces[i].V1 : pieces[i].V2]);
					owner.Add(pieces[i].Front);
				}

				List<Linedef> segments = new List<Linedef>();
				Linedef current = line;
				foreach(Pt cut in cuts)
				{
					Linedef next = current.Split(GetVertex(cut));
					if(next == null) throw new InvalidOperationException("Could not split linedef " + line.Index + ".");
					segments.Add(current);
					current = next;
				}
				segments.Add(current);

				for(int i = 0; i < segments.Count; i++)
				{
					Linedef segment = segments[i];
					int sector = owner[i];
					if(sector == 0) continue;

					Sidedef ours = front ? segment.Front : segment.Back;
					if(sector == Plan.NoSector)
					{
						// Buried in rock. Only plain one-sided walls can end up here.
						if(segment.Front != null && segment.Back != null) continue;
						maybeunused.Add(segment.Start);
						maybeunused.Add(segment.End);
						segment.Dispose();
					}
					else
					{
						ours.SetSector(sectors[sector]);
					}
				}
			}
		}

		private void CreateLines()
		{
			foreach(PlanLine p in plan.Lines)
			{
				if(p.SourceId >= 0) continue;

				Linedef line = map.CreateLinedef(GetVertex(plan.Vertices[p.V1]), GetVertex(plan.Vertices[p.V2]));
				if(line == null) throw new InvalidOperationException("The map has no room for more linedefs.");

				Sidedef front = AddSide(line, true, p.Front, p.FrontSide);
				if(p.Back != Plan.NoSector) AddSide(line, false, p.Back, p.BackSide);
				line.ApplySidedFlags();

				if(p.LowerUnpegged) line.SetFlag(General.Map.Config.LowerUnpeggedFlag, true);
				if(p.DoorTrack) front.OffsetX = 0;
				if(p.DoorUse) MakeDoorLine(line);
				line.UpdateCache();
			}
		}

		private Sidedef AddSide(Linedef line, bool front, int sector, PlanSide textures)
		{
			Sidedef side = map.CreateSidedef(line, front, sectors[sector]);
			if(side == null) throw new InvalidOperationException("The map has no room for more sidedefs.");
			side.SetTextureHigh(textures.Upper);
			side.SetTextureMid(textures.Middle);
			side.SetTextureLow(textures.Lower);
			side.OffsetX = textures.OffsetX;
			return side;
		}

		// Uses the door settings of the game configuration, like the Make Door action does
		private void MakeDoorLine(Linedef line)
		{
			line.Action = General.Map.Config.MakeDoorAction;
			line.Activate = General.Map.Config.MakeDoorActivate;
			foreach(KeyValuePair<string, bool> flag in General.Map.Config.MakeDoorFlags)
				line.SetFlag(flag.Key, flag.Value);

			for(int i = 0; i < Linedef.NUM_ARGS; i++)
			{
				if(General.Map.Config.MakeDoorArgs[i] == -1)
				{
					// This format refers to the door sector by tag
					Sector door = line.Back.Sector;
					if(door.Tag == 0) door.Tag = map.GetNewTag();
					line.Args[i] = door.Tag;
				}
				else
				{
					line.Args[i] = General.Map.Config.MakeDoorArgs[i];
				}
			}
		}

		private void RemoveOrphans()
		{
			foreach(Vertex v in maybeunused)
				if(!v.IsDisposed && v.Linedefs.Count == 0) v.Dispose();
		}

		private void CreateThings()
		{
			foreach(PlanThing p in plan.Things)
			{
				Thing t = map.CreateThing();
				if(t == null) return;

				General.Settings.ApplyDefaultThingSettings(t);
				t.Type = p.Type;
				t.Move(new Vector2D(p.Position.X, p.Position.Y));
				t.Rotate(p.Angle);

				if(General.Map.UDMF)
				{
					t.SetFlag("skill1", p.Easy);
					t.SetFlag("skill2", p.Easy);
					t.SetFlag("skill3", p.Medium);
					t.SetFlag("skill4", p.Hard);
					t.SetFlag("skill5", p.Hard);
				}
				else
				{
					t.SetFlag("1", p.Easy);
					t.SetFlag("2", p.Medium);
					t.SetFlag("4", p.Hard);
				}

				t.UpdateConfiguration();
			}
		}
	}
}
