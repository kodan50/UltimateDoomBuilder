using System;
using System.Collections.Generic;
using CodeImp.DoomBuilder.Geometry;
using CodeImp.DoomBuilder.Map;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Draws the empty sector that an area beyond a line is then generated in.</summary>
	internal class ExpandBuilder
	{
		private const int DoorDepth = 16; // also the depth of the frame on each side of a door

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

			if(existingdoor) JoinDoor(opening, area, wall);
			else if(adddoor) AddDoor(opening, area, wall, height);
			else Join(opening, area, wall);

			foreach(Linedef l in map.Linedefs) l.UpdateCache();
			return area;
		}

		// Makes the opening lead straight into the new area
		private void Join(Linedef opening, Sector area, string wall)
		{
			Sidedef near = opening.Front;
			Sidedef far = AddBack(opening, area);
			near.SetTextureMid("-");
			near.SetTextureHigh(wall);
			far.SetTextureHigh(wall);
		}

		// The opening is the far face of a door that is already there. A frame as high as the
		// door's picture goes between it and the new area.
		private void JoinDoor(Linedef opening, Sector area, string wall)
		{
			string face = DoorFace(opening);
			Sector frame = NewFrame(face, area.CeilHeight, wall);

			Vertex a = opening.Start, b = opening.End;
			opening.Front.SetTextureMid("-");
			AddBack(opening, frame);
			Linedef into = Slice(ref a, ref b, area, frame, false);
			into.Front.SetTextureHigh(wall);

			// A door is used from the new side too: that needs the line facing this way
			opening.FlipVertices();
			opening.FlipSidedefs();
			opening.Front.SetTextureHigh(face);
			MakeDoorLine(opening);
		}

		// A frame, a door and another frame behind the opening, between the room and the new area
		private void AddDoor(Linedef opening, Sector area, string wall, int height)
		{
			string face = DoorTexture(opening.Start.Position, opening.End.Position);
			Sector nearframe = NewFrame(face, room.FloorHeight + height, wall);
			Sector door = NewSector(room.FloorHeight, room.FloorHeight, wall);
			door.SetCeilTexture("FLAT23");
			Sector farframe = NewFrame(face, room.FloorHeight + height, wall);

			Vertex a = opening.Start, b = opening.End;
			Sidedef near = opening.Front;
			AddBack(opening, nearframe);
			near.SetTextureMid("-");
			if(room.CeilHeight > nearframe.CeilHeight) near.SetTextureHigh(wall);

			// Each slice comes off the new area, so the line before it then borders the next sector
			Linedef first = Slice(ref a, ref b, area, nearframe, false);
			Linedef second = Slice(ref a, ref b, area, door, true);
			first.Front.SetSector(door);
			Linedef last = Slice(ref a, ref b, area, farframe, false);
			second.Front.SetSector(farframe);

			first.FlipVertices();
			first.FlipSidedefs();
			first.Front.SetTextureHigh(face);
			MakeDoorLine(first);
			second.Front.SetTextureHigh(face);
			MakeDoorLine(second);
			last.Front.SetTextureHigh(wall);
		}

		private Sidedef AddBack(Linedef line, Sector sector)
		{
			Sidedef side = map.CreateSidedef(line, false, sector);
			if(side == null) throw new InvalidOperationException("The map has no room for more sidedefs.");
			line.ApplySidedFlags();
			return side;
		}

		private Sector NewFrame(string face, int highest, string wall)
		{
			int limit = IsDoor(room) ? highest : Math.Min(highest, room.CeilHeight);
			int top = Math.Min(room.FloorHeight + RoomStyle.DoorHeight(face), limit);
			Sector frame = NewSector(room.FloorHeight, top, wall);
			frame.SetCeilTexture("FLAT20");
			return frame;
		}

		// Cuts the next strip of the way in off the new area and gives it to another sector.
		// Returns the line between them, its front on the area; a and b move on to its ends.
		private Linedef Slice(ref Vertex a, ref Vertex b, Sector area, Sector into, bool track)
		{
			Vector2D along = (b.Position - a.Position).GetNormal();
			Vector2D away = new Vector2D(-along.y, along.x) * DoorDepth;
			Vertex c = NewVertex(ToPt(a.Position + away)), d = NewVertex(ToPt(b.Position + away));

			SideWall(a, c, area, into, track);
			SideWall(b, d, area, into, track);

			Linedef line = map.CreateLinedef(d, c);
			if(line == null) throw new InvalidOperationException("The map has no room for more linedefs.");
			map.CreateSidedef(line, true, area);
			AddBack(line, into);
			line.UpdateCache();
			a = c;
			b = d;
			return line;
		}

		// The side walls of the way in are cut at the end of the strip
		private void SideWall(Vertex corner, Vertex inner, Sector area, Sector into, bool track)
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
			Linedef piece = fromcorner ? side : rest;
			piece.Front.SetSector(into);
			if(track)
			{
				piece.Front.SetTextureMid("DOORTRAK");
				piece.SetFlag(General.Map.Config.LowerUnpeggedFlag, true);
			}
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

		// A door picture as wide as the opening
		private static string DoorTexture(Vector2D start, Vector2D end)
		{
			bool wide = (end - start).GetLength() > 96;
			return wide && General.Map.Data.GetTextureExists("BIGDOOR2") ? "BIGDOOR2" : "DOOR3";
		}

		// What the door that is there shows on its other face
		private string DoorFace(Linedef opening)
		{
			foreach(Sidedef side in opening.Front.Sector.Sidedefs)
			{
				if(side.Other == null) continue;
				string texture = side.Other.HighTexture;
				if(texture != null && texture.Contains("DOOR")) return texture;
			}
			return DoorTexture(opening.Start.Position, opening.End.Position);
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
