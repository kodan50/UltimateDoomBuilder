using System;
using System.Drawing;
using System.Windows.Forms;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>How big the area beyond a line should be. What fills it is chosen afterwards.</summary>
	internal class ExpandForm : Form
	{
		private readonly NumericUpDown width = new NumericUpDown(), depth = new NumericUpDown(), height = new NumericUpDown();
		private readonly TrackBar irregular = new TrackBar();
		private readonly CheckBox door = new CheckBox();
		private readonly int seed;

		public ExpansionSettings Shape
		{
			get { return new ExpansionSettings { Width = (int)width.Value, Depth = (int)depth.Value, Irregularity = irregular.Value, Seed = seed }; }
		}
		public int RoomHeight { get { return (int)height.Value; } }
		public bool AddDoor { get { return door.Checked; } }

		public ExpandForm(ExpansionSettings shape, int roomheight, bool adddoor, bool hasdoor)
		{
			seed = shape.Seed;
			Text = "Generate Area Beyond Line";
			AutoScaleMode = AutoScaleMode.Font;
			ClientSize = new Size(320, 270);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			StartPosition = FormStartPosition.CenterParent;
			MinimizeBox = false;
			MaximizeBox = false;
			ShowInTaskbar = false;

			Number(width, "How wide (up to)", 15, 256, Expansion.MaxSize, 256, shape.Width);
			Number(depth, "How far (up to)", 47, 256, Expansion.MaxSize, 256, shape.Depth);
			Number(height, "Ceiling height", 79, 128, 384, 16, roomheight);

			Controls.Add(new Label { Text = "Outline:   solid block ... ragged", Location = new Point(12, 115), AutoSize = true });
			irregular.AutoSize = false;
			irregular.SetBounds(12, 135, 296, 36);
			irregular.Maximum = 100;
			irregular.TickFrequency = 25;
			irregular.Value = Math.Max(0, Math.Min(100, shape.Irregularity));
			Controls.Add(irregular);

			door.SetBounds(12, 177, 296, 23);
			door.Text = hasdoor ? "Uses the door that is there" : "Put a door in the way through";
			door.Checked = !hasdoor && adddoor;
			door.Enabled = !hasdoor;
			Controls.Add(door);

			Controls.Add(new Label { Text = "Next: style, theme, how crowded, monsters.", Location = new Point(12, 207), AutoSize = true });

			Button ok = new Button { Text = "Next", DialogResult = DialogResult.OK };
			ok.SetBounds(126, 232, 88, 28);
			Button cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
			cancel.SetBounds(220, 232, 88, 28);
			Controls.Add(ok);
			Controls.Add(cancel);
			AcceptButton = ok;
			CancelButton = cancel;
		}

		private void Number(NumericUpDown box, string text, int y, int min, int max, int step, int value)
		{
			Controls.Add(new Label { Text = text, Location = new Point(12, y + 2), AutoSize = true });
			box.SetBounds(200, y, 108, 23);
			box.Minimum = min;
			box.Maximum = max;
			box.Increment = step;
			box.Value = Math.Max(min, Math.Min(max, value));
			Controls.Add(box);
		}
	}
}
