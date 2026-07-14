using System;
using System.Drawing;
using System.Windows.Forms;

namespace WaterPhysicsApp
{
    public class MainForm : Form
    {
        private PictureBox canvas;
        private FluidSimulator sim;
        private System.Windows.Forms.Timer timer;
        private int tileSize = 4;
        private int brush = 4;
        private bool drawingSolid = false;
        private bool drawingWater = false;

        public MainForm()
        {
            Text = "Simulation d'eau - Copie de style Terraria/Starbound (démo)";
            Width = 800;
            Height = 600;

            canvas = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.Black };
            Controls.Add(canvas);

            int gridW = 200; // adjustable
            int gridH = 150;

            sim = new FluidSimulator(gridW, gridH);

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 30; // ~33fps
            timer.Tick += Timer_Tick;
            timer.Start();

            canvas.Paint += Canvas_Paint;
            canvas.MouseDown += Canvas_MouseDown;
            canvas.MouseMove += Canvas_MouseMove;
            canvas.MouseUp += Canvas_MouseUp;
            canvas.MouseWheel += Canvas_MouseWheel;

            // enable mouse wheel on PictureBox
            canvas.Focus();

            // initialize floor
            for (int x = 0; x < gridW; x++)
                sim.Set(x, gridH - 1, Tile.Solid);
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            // advance a few steps per tick for smoother motion
            for (int i = 0; i < 2; i++) sim.Update();
            canvas.Invalidate();
        }

        private void Canvas_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            int cols = sim.Width;
            int rows = sim.Height;
            using var bmp = new Bitmap(cols * tileSize, rows * tileSize);
            using (var g2 = Graphics.FromImage(bmp))
            {
                g2.Clear(Color.Black);
                float maxP = Math.Max(1f, sim.GetMaxPressure());
                for (int x = 0; x < cols; x++)
                {
                    for (int y = 0; y < rows; y++)
                    {
                        var t = sim.Get(x, y);
                        if (t == Tile.Solid)
                        {
                            g2.FillRectangle(Brushes.SaddleBrown, x * tileSize, y * tileSize, tileSize, tileSize);
                            continue;
                        }

                        float vol = sim.GetVolume(x, y); // [0..MaxVolume]
                        if (vol <= 0f) continue;

                        // meilleur gradient : combine volume local et pression hydrostatique
                        float vnorm = Math.Clamp(vol / sim.MaxVolume, 0f, 1f);
                        float p = sim.GetPressure(x, y);
                        float pn = Math.Clamp(p / maxP, 0f, 1f);

                        // pondération : privilégie la pression pour rendre sombre les colonnes profondes
                        // utilise sqrt sur vnorm pour amplifer petites nappes
                        float mix = (float)(0.4 * Math.Sqrt(vnorm) + 0.6 * pn);
                        mix = Math.Clamp(mix, 0f, 1f);

                        var lightBlue = Color.FromArgb(135, 206, 250); // light sky blue
                        var darkBlue = Color.FromArgb(0, 40, 120); // darker blue for better contrast
                        int r = (int)(lightBlue.R * (1 - mix) + darkBlue.R * mix);
                        int gcol = (int)(lightBlue.G * (1 - mix) + darkBlue.G * mix);
                        int b = (int)(lightBlue.B * (1 - mix) + darkBlue.B * mix);
                        r = Math.Clamp(r, 0, 255);
                        gcol = Math.Clamp(gcol, 0, 255);
                        b = Math.Clamp(b, 0, 255);

                        using var brush = new SolidBrush(Color.FromArgb(255, r, gcol, b));
                        g2.FillRectangle(brush, x * tileSize, y * tileSize, tileSize, tileSize);
                    }
                }
            }

            // scale to canvas size while preserving pixel look
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(bmp, new Rectangle(0, 0, canvas.Width, canvas.Height));
        }

        private void Canvas_MouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) drawingSolid = true;
            if (e.Button == MouseButtons.Right) drawingWater = true;
            PaintAt(e.Location);
        }

        private void Canvas_MouseMove(object? sender, MouseEventArgs e)
        {
            if (drawingSolid || drawingWater)
                PaintAt(e.Location);
        }

        private void Canvas_MouseUp(object? sender, MouseEventArgs e)
        {
            drawingSolid = false;
            drawingWater = false;
        }

        private void Canvas_MouseWheel(object? sender, MouseEventArgs e)
        {
            if (e.Delta > 0) brush = Math.Min(64, brush + 1);
            else brush = Math.Max(1, brush - 1);
        }

        private void PaintAt(Point p)
        {
            // map screen coords to grid
            float scaleX = (float)sim.Width * tileSize / canvas.Width;
            float scaleY = (float)sim.Height * tileSize / canvas.Height;
            int gx = Math.Clamp((int)(p.X * scaleX) / tileSize, 0, sim.Width - 1);
            int gy = Math.Clamp((int)(p.Y * scaleY) / tileSize, 0, sim.Height - 1);

            int r = brush;
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    int x = gx + dx;
                    int y = gy + dy;
                    if (x < 0 || x >= sim.Width || y < 0 || y >= sim.Height) continue;
                    if (drawingSolid) sim.Set(x, y, Tile.Solid);
                    if (drawingWater) sim.Set(x, y, Tile.Water);
                }
        }
    }
}
