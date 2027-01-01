using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Draws the empty sector that an area beyond a line is then generated in.</summary>
	internal class ExpandBuilder
	{
		private const int DoorDepth = 16;

		private readonly Linedef line;   // the line to build beyond; its back is empty
		private readonly Sector room;    // the sector on its front
		private readonly bool existingdoor;
		private readonly MapSet map;

		/// <summary>True when the chosen line already belongs to a door.</summary>
		public bool HasDoor { get { return existingdoor; } }

		public ExpandBuilder(Linedef selected)
		{
			map = General.Map.Map;
			if(selected.Front == null) throw new InvalidOperationException("That line has no front side.");

			if(selected.Back == null)
			{
				line = selected;
				existingdoor = IsDoor(selected.Front.Sector);
			}
			else
			{
				Sector door = IsDoor(selected.Back.Sector) ? selected.Back.Sector : (IsDoor(selected.Front.Sector) ? selected.Front.Sector : null);
				if(door == null) throw new InvalidOperationException("That line already has something behind it. Pick a one-sided wall, or a door that leads nowhere.");

				// The far face of the door: its one-sided line that runs alongside the chosen one
				Vector2D along = (selected.End.Position - selected.Start.Position).GetNormal();
				double best = 0;
				foreach(Sidedef side in door.Sidedefs)
				{
					Linedef other = side.Line;
					if(other == selected || other.Back != null || !side.IsFront) continue;
					Vector2D direction = (other.End.Position - other.Start.Position).GetNormal();
					double cross = Math.Abs(along.x * direction.y - along.y * direction.x);
					Vector2D apart = other.Start.Position - selected.Start.Position;
					double distance = Math.Abs(along.x * apart.y - along.y * apart.x);
					if(cross < 0.01 && distance > 1 && other.Length >= Expansion.Cell && other.Length > best)
					{
						best = other.Length;
						line = other;
					}
				}
				if(line == null) throw new InvalidOperationException("That door already leads somewhere.");
				existingdoor = true;
			}
			if(!existingdoor && (selected.Action != 0 || selected.Tag != 0))
				throw new InvalidOperationException("That line does something already (a switch, exit or the like). Pick a plain wall.");

			// The new area takes its looks from the room, not from the inside of a door
			room = line.Front.Sector;
			if(IsDoor(room))
			{
				foreach(Sidedef side in room.Sidedefs)
				{
					if(side.Other == null || IsDoor(side.Other.Sector)) continue;
					room = side.Other.Sector;
					break;
				}
			}
		}

		private static bool IsDoor(Sector s) { return s.CeilHeight - s.FloorHeight < 8; }

		/// <summary>Adds the new sector to the map and returns it. The caller looks after undo.</summary>
		public Sector Draw(ExpansionSettings settings, int height, bool adddoor)
		{
			List<Segment> segments = new List<Segment>();
			foreach(Linedef l in map.Linedefs)
				segments.Add(new Segment(ToPt(l.Start.Position), ToPt(l.End.Position)));

			Expansion shape = Expansion.Build(segments, ToPt(line.Start.Position), ToPt(line.End.Position), settings);

			string wall = WallTexture();
			Sector area = NewSector(room.FloorHeight, room.FloorHeight + height, wall);

			// Cut the opening out of the line
			Linedef opening = line;
			if(Pt.Distance(ToPt(opening.Start.Position), shape.OpeningStart) > 0.5) opening = Split(opening, shape.OpeningStart);
			if(Pt.Distance(ToPt(opening.End.Position), shape.OpeningEnd) > 0.5) Split(opening, shape.OpeningEnd);
			Vertex first = opening.Start, last = opening.End;

			// The walls of the new area
			for(int l = 0; l < shape.Loops.Count; l++)
			{
				List<Pt> loop = shape.Loops[l];
				Vertex[] corners = new Vertex[loop.Count];
				for(int i = 0; i < loop.Count; i++)
				{
					if(l == 0 && i == 0) corners[i] = first;
					else if(l == 0 && i == loop.Count - 1) corners[i] = last;
					else corners[i] = NewVertex(loop[i]);
				}
				for(int i = 0; i < (l == 0 ? loop.Count - 1 : loop.Count); i++)
					OneSided(corners[i], corners[(i + 1) % loop.Count], area, wall);
			}

			bool makedoor = adddoor && !existingdoor;
			if(makedoor) AddDoor(opening, area, wall);
			else Join(opening, area, wall);

			foreach(Sidedef side in area.Sidedefs) side.Line.UpdateCache();
			return area;
		}

		// Makes the opening lead straight into the new area, through an existing door if there is one
		private void Join(Linedef opening, Sector area, string wall)
		{
			Sidedef near = opening.Front;
			Sidedef far = map.CreateSidedef(opening, false, area);
			if(far == null) throw new InvalidOperationException("The map has no room for more sidedefs.");
			opening.ApplySidedFlags();
			near.SetTextureMid("-");

			if(existingdoor)
			{
				// A door is used from the new side too: that needs the line facing this way
				string face = DoorTexture();
				opening.FlipVertices();
				opening.FlipSidedefs();
				opening.Front.SetTextureHigh(face);
				MakeDoorLine(opening);
			}
			else
			{
				near.SetTextureHigh(wall);
				far.SetTextureHigh(wall);
			}
		}

		// A new door sector behind the opening, between the room and the new area
		private void AddDoor(Linedef opening, Sector area, string wall)
		{
			Vector2D start = opening.Start.Position, end = opening.End.Position;
			Vector2D along = (end - start).GetNormal();
			Vector2D away = new Vector2D(-along.y, along.x) * DoorDepth;

			Sector door = NewSector(room.FloorHeight, room.FloorHeight, wall);
			door.SetCeilTexture("FLAT23");

			Vertex a = opening.Start, b = opening.End;
			Vertex c = NewVertex(ToPt(start + away)), d = NewVertex(ToPt(end + away));

			// The neck's side walls are cut where the door ends, and the part in the door becomes its track
			Track(a, c, area, door);
			Track(b, d, area, door);

			Sidedef near = opening.Front;
			map.CreateSidedef(opening, false, door);
			opening.ApplySidedFlags();
			near.SetTextureMid("-");
			near.SetTextureHigh(DoorTexture());
			MakeDoorLine(opening);

			Linedef back = map.CreateLinedef(d, c); // faces the new area, which the door is used from
			Sidedef outer = map.CreateSidedef(back, true, area);
			map.CreateSidedef(back, false, door);
			back.ApplySidedFlags();
			outer.SetTextureHigh(DoorTexture());
			MakeDoorLine(back);
		}

		private void Track(Vertex corner, Vertex inner, Sector area, Sector door)
		{
			// The wall that starts or ends at this corner and passes through the new vertex
			Linedef side = null;
			foreach(Linedef l in corner.Linedefs)
			{
				if(l.Front == null || l.Front.Sector != area || l.Back != null) continue;
				// New lines have no measurements worked out yet, so go by their ends
				Vector2D whole = (l.Start == corner ? l.End : l.Start).Position - corner.Position, part = inner.Position - corner.Position;
				if(Math.Abs(whole.x * part.y - whole.y * part.x) < 0.5 && whole.x * part.x + whole.y * part.y > 0 && part.GetLengthSq() < whole.GetLengthSq()) side = l;
			}
			if(side == null) throw new InvalidOperationException("There is no room for a door there. Try again without one.");

			bool fromcorner = side.Start == corner;
			side.UpdateCache();
			Linedef rest = side.Split(inner);
			if(rest == null) throw new InvalidOperationException("Could not make the door.");
			Linedef track = fromcorner ? side : rest;
			track.Front.SetSector(door);
			track.Front.SetTextureMid("DOORTRAK");
			track.SetFlag(General.Map.Config.LowerUnpeggedFlag, true);
		}

		private void OneSided(Vertex a, Vertex b, Sector s, string wall)
		{
			Linedef l = map.CreateLinedef(a, b);
			if(l == null) throw new InvalidOperationException("The map has no room for more linedefs.");
			Sidedef side = map.CreateSidedef(l, true, s);
			if(side == null) throw new InvalidOperationException("The map has no room for more sidedefs.");
			side.SetTextureMid(wall);
			l.ApplySidedFlags();
		}

		private Sector NewSector(int floor, int ceiling, string wall)
		{
			Sector s = map.CreateSector();
			if(s == null) throw new InvalidOperationException("The map has no room for more sectors.");
			s.FloorHeight = floor;
			s.CeilHeight = ceiling;
			s.SetFloorTexture(room.FloorTexture);
			s.SetCeilTexture(room.CeilTexture);
			s.Brightness = room.Brightness;
			return s;
		}

		private Vertex NewVertex(Pt p)
		{
			Vertex v = map.CreateVertex(new Vector2D(p.X, p.Y));
			if(v == null) throw new InvalidOperationException("The map has no room for more vertices.");
			return v;
		}

		private Linedef Split(Linedef l, Pt at)
		{
			l.UpdateCache();
			Linedef rest = l.Split(NewVertex(at));
			if(rest == null) throw new InvalidOperationException("Could not split the line.");
			return rest;
		}

		// The longest plain wall of the room the area grows out of
		private string WallTexture()
		{
			Dictionary<string, double> lengths = new Dictionary<string, double>();
			string best = "STARTAN2";
			double longest = 0;
			foreach(Sidedef side in room.Sidedefs)
			{
				string texture = side.MiddleTexture;
				if(side.Other != null || texture == null || texture == "-" || texture.StartsWith("DOOR")) continue;
				double total;
				lengths.TryGetValue(texture, out total);
				lengths[texture] = total += side.Line.Length;
				if(total > longest) { longest = total; best = texture; }
			}
			return best;
		}

		private static string DoorTexture()
		{
			return General.Map.Data.GetTextureExists("BIGDOOR2") ? "BIGDOOR2" : "DOOR3";
		}

		// Uses the door settings of the game configuration, like the Make Door action does
		private void MakeDoorLine(Linedef l)
		{
			l.Action = General.Map.Config.MakeDoorAction;
			l.Activate = General.Map.Config.MakeDoorActivate;
			foreach(KeyValuePair<string, bool> flag in General.Map.Config.MakeDoorFlags)
				l.SetFlag(flag.Key, flag.Value);

			for(int i = 0; i < Linedef.NUM_ARGS; i++)
			{
				if(General.Map.Config.MakeDoorArgs[i] == -1)
				{
					Sector door = l.Back.Sector;
					if(door.Tag == 0) door.Tag = map.GetNewTag();
					l.Args[i] = door.Tag;
				}
				else l.Args[i] = General.Map.Config.MakeDoorArgs[i];
			}
		}

		private static Pt ToPt(Vector2D v) { return new Pt(v.x, v.y); }
	}
}
