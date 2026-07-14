using System;

namespace WaterPhysicsApp
{
    public enum Tile : byte
    {
        Empty = 0,
        Solid = 1,
        Water = 2
    }

    public class FluidSimulator
    {
        public int Width { get; }
        public int Height { get; }

        private bool[,] solid;
        private float[,] water; // volume per cell [0..1]
        private float[,] pressure; // hydrostatic pressure per cell (relative units)
        private Random rnd = new Random();

        public float MaxVolume { get; set; } = 1f;
        // minimal fill threshold: below this, a tile is considered empty and its water will try to move
        public float MinCellVolume { get; set; } = 0.06f;

        public FluidSimulator(int width, int height)
        {
            Width = width;
            Height = height;
            solid = new bool[width, height];
            water = new float[width, height];
            pressure = new float[width, height];
        }

        // keep backward-compatible API for renderer
        public Tile Get(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return Tile.Solid;
            if (solid[x, y]) return Tile.Solid;
            return water[x, y] > 0.01f ? Tile.Water : Tile.Empty;
        }

        // Set tile: Solid clears water; Water sets to full; Empty clears both
        public void Set(int x, int y, Tile t)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return;
            if (t == Tile.Solid)
            {
                solid[x, y] = true;
                water[x, y] = 0f;
            }
            else if (t == Tile.Water)
            {
                solid[x, y] = false;
                water[x, y] = MaxVolume;
            }
            else
            {
                solid[x, y] = false;
                water[x, y] = 0f;
            }
        }

        public void ClearAll()
        {
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    solid[x, y] = false;
                    water[x, y] = 0f;
                    pressure[x, y] = 0f;
                }
        }

        // Volume-based update with relaxation
        public void Update()
        {
            var next = new float[Width, Height];
            // copy water into next for solids=0 and keep solids marked
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    next[x, y] = solid[x, y] ? 0f : water[x, y];

            // 1) Downward greedy pass (gravity) - do a few substeps so water can fall multiple cells per update
            int gravitySubsteps = 3;
            float minTransfer = 1e-3f; // allow small volumes to move instead of getting stuck
            for (int g = 0; g < gravitySubsteps; g++)
            {
                for (int y = Height - 2; y >= 0; y--)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        if (solid[x, y]) continue;
                        if (next[x, y] <= 0f) continue; // use next because we update it in-substep
                        if (solid[x, y + 1]) continue;

                        float capacity = MaxVolume - next[x, y + 1];
                        if (capacity <= 0f) continue;
                        // move up to either all water or capacity, but limit per substep to avoid instant tunneling
                        float transfer = Math.Min(next[x, y], capacity);
                        // small cap per substep to avoid teleporting enormous volumes; allow larger for falling
                        float maxPerSubstep = MaxVolume; // full cell allowed
                        transfer = Math.Min(transfer, maxPerSubstep);
                        if (transfer <= 0f) continue;
                        next[x, y] -= transfer;
                        next[x, y + 1] += transfer;
                    }
                }
            }

            // 2) Relaxation passes to equalize volumes horizontally and slightly vertically
            int relaxIters = 6;
            float horizontalFactor = 0.5f; // fraction of difference to move each iter
            float verticalFactor = 0.5f; // downward relaxation (moderate)
            float minRelMove = 5e-4f; // minimal movement during relaxation to avoid tiny pockets staying

            for (int iter = 0; iter < relaxIters; iter++)
            {
                // vertical balancing (downwards preference)
                for (int y = Height - 2; y >= 0; y--)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        if (solid[x, y] || solid[x, y + 1]) continue;
                        float a = next[x, y];
                        float b = next[x, y + 1];
                        float diff = (a - b) / 2f;
                        if (diff <= 0f) continue;
                        float move = diff * verticalFactor;
                        move = Math.Min(move, a);
                        move = Math.Min(move, MaxVolume - b);
                        if (move < minRelMove && a > minRelMove && (MaxVolume - b) > minRelMove)
                        {
                            move = Math.Min(minRelMove, Math.Min(a, MaxVolume - b));
                        }
                        if (move <= 1e-6f) continue;
                        next[x, y] -= move;
                        next[x, y + 1] += move;
                    }
                }

                // symmetric horizontal pair transfers to ensure flow both directions
                bool leftToRight = (iter % 2 == 0);
                if (leftToRight)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        for (int x = 0; x < Width - 1; x++)
                        {
                            if (solid[x, y] || solid[x + 1, y]) continue;
                            float left = next[x, y];
                            float right = next[x + 1, y];
                            float delta = (left - right) * 0.5f * horizontalFactor;
                            if (Math.Abs(delta) < minRelMove) continue;
                            if (delta > 0f)
                            {
                                // move from left to right
                                float move = Math.Min(delta, Math.Min(left, MaxVolume - right));
                                if (move <= 0f) continue;
                                next[x, y] -= move;
                                next[x + 1, y] += move;
                            }
                            else
                            {
                                // move from right to left
                                float move = Math.Min(-delta, Math.Min(right, MaxVolume - left));
                                if (move <= 0f) continue;
                                next[x, y] += move;
                                next[x + 1, y] -= move;
                            }
                        }
                    }
                }
                else
                {
                    for (int y = 0; y < Height; y++)
                    {
                        for (int x = Width - 2; x >= 0; x--)
                        {
                            if (solid[x, y] || solid[x + 1, y]) continue;
                            float left = next[x, y];
                            float right = next[x + 1, y];
                            float delta = (left - right) * 0.5f * horizontalFactor;
                            if (Math.Abs(delta) < minRelMove) continue;
                            if (delta > 0f)
                            {
                                float move = Math.Min(delta, Math.Min(left, MaxVolume - right));
                                if (move <= 0f) continue;
                                next[x, y] -= move;
                                next[x + 1, y] += move;
                            }
                            else
                            {
                                float move = Math.Min(-delta, Math.Min(right, MaxVolume - left));
                                if (move <= 0f) continue;
                                next[x, y] += move;
                                next[x + 1, y] -= move;
                            }
                        }
                    }
                }
            }

            // small diffusion to neighbors (optional) to smooth
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (solid[x, y]) { water[x, y] = 0f; continue; }
                    // clamp and snap tiny volumes to zero
                    float v = next[x, y];
                    if (v < 1e-4f) v = 0f;
                    if (v > MaxVolume) v = MaxVolume;
                    water[x, y] = v;
                }
            }

            // Remove very small fills: try to move them down/sideways, otherwise clear
            for (int y = Height - 2; y >= 0; y--)
            {
                for (int x = 0; x < Width; x++)
                {
                    float v = water[x, y];
                    if (v > 0f && v < MinCellVolume)
                    {
                        // try down
                        if (!solid[x, y + 1] && water[x, y + 1] + v <= MaxVolume)
                        {
                            water[x, y + 1] += v;
                            water[x, y] = 0f;
                            continue;
                        }

                        // try left
                        int lx = x - 1;
                        if (lx >= 0 && !solid[lx, y] && water[lx, y] + v <= MaxVolume)
                        {
                            water[lx, y] += v;
                            water[x, y] = 0f;
                            continue;
                        }

                        // try right
                        int rx = x + 1;
                        if (rx < Width && !solid[rx, y] && water[rx, y] + v <= MaxVolume)
                        {
                            water[rx, y] += v;
                            water[x, y] = 0f;
                            continue;
                        }

                        // otherwise clear tiny remainder to avoid many partially filled cells
                        water[x, y] = 0f;
                    }
                }
            }

            // compute simple hydrostatic pressure: cumulative water volume below each cell
            for (int x = 0; x < Width; x++)
            {
                float acc = 0f;
                for (int y = Height - 1; y >= 0; y--)
                {
                    if (solid[x, y])
                    {
                        acc = 0f; // solid resets accumulated column pressure
                        pressure[x, y] = 0f;
                        continue;
                    }
                    acc += water[x, y];
                    // pressure proportional to accumulated column volume (relative units)
                    pressure[x, y] = acc;
                }
            }
        }

        // expose volume/pressure for rendering
        public float GetVolume(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return 0f;
            return water[x, y];
        }

        public float GetPressure(int x, int y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return 0f;
            return pressure[x, y];
        }

        public float GetMaxPressure()
        {
            float m = 0f;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                    if (pressure[x, y] > m) m = pressure[x, y];
            return m;
        }
    }
}
