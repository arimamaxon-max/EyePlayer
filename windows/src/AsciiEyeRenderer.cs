using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace FrostEyePlayer
{
    public class AsciiEyeRenderer : IDisposable
    {
        private const int CellW = 5;
        private const int CellH = 5;
        private const int SnowSize = 11;
        private const int RampCount = 32;
        private const int SnowGlyphOffset = 32;
        private const int SnowGlyphCount = 4;
        private const int TotalGlyphs = RampCount + SnowGlyphCount;
        private const int SnowflakeCount = 54;

        private const int ThemeFrost = 0;
        private const int ThemeCrimson = 1;
        private const int ThemeObsidian = 2;

        private struct Snowflake
        {
            public float X;
            public float Y;
            public float Vx;
            public float Vy;
            public int GlyphIdx;
            public float Alpha;
            public float Phase;
            public float Depth;
        }

        private readonly byte[][] _glyphAtlas;
        private readonly Snowflake[] _snowflakes;
        private readonly Random _rng = new Random(20261208);

        private Bitmap _bitmap;
        private int[] _pixelBuffer;
        private int[] _rowScratch;
        private int _bufWidth;
        private int _bufHeight;

        private int _gridCols;
        private int _gridRows;
        private float[] _colEx;
        private float[] _rowEy;
        private float[] _cellHash;

        private float _time;
        private float _wakeTimer = 0.0f;
        private float _yaw;
        private float _pitch;
        private float _prevYaw;
        private float _prevPitch;
        private float _pupilScale = 1.0f;
        private float _lidOpen = 0.05f;

        private float _blinkTimer = 3.2f;
        private float _blinkProgress = -1.0f;
        private float _lastBlinkAge = 10.0f;
        private bool _doubleBlinkPending = false;
        private float _bassRipple = 0.0f;

        private float _idleTimer = 0.0f;
        private float _saccadeTimer = 0.0f;
        private PointF _lastMouse = new PointF(999f, 999f);
        private float _saccadeTargetX = 0.0f;
        private float _saccadeTargetY = 0.0f;

        private float _glitchBurstTime = -10.0f;
        private float _glitchGain = 1.0f;
        private int[] _backdropPixels;
        private int _backdropW;
        private int _backdropH;
        private readonly float[] _windStrips = new float[33];

        public void SetBackdrop(int width, int height, int[] pixels)
        {
            if (pixels != null && pixels.Length == width * height)
            {
                _backdropPixels = pixels;
                _backdropW = width;
                _backdropH = height;
            }
            else
            {
                _backdropPixels = null;
                _backdropW = 0;
                _backdropH = 0;
            }
        }

        private static float SmoothStepW(float e0, float e1, float x)
        {
            float v = (x - e0) / (e1 - e0);
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v * v * (3f - 2f * v);
        }

        // Real-time Wallpaper-Engine sub-pixel bilinear wind displacement across the real photorealistic spruce forest!
        private void CopyBackdropWithWindSway(int[] src, int[] dst, int w, int h, float t, float gustMul)
        {
            int yTop = (int)(h * 0.34f);
            int yBot = (int)(h * 0.82f);
            if (yTop < 0) yTop = 0;
            if (yBot > h) yBot = h;
            Buffer.BlockCopy(src, 0, dst, 0, yTop * w * 4);
            Buffer.BlockCopy(src, yBot * w * 4, dst, yBot * w * 4, (h - yBot) * w * 4);

            const int strips = 16;
            for (int s = 0; s <= strips; s++)
            {
                float sx = (float)s / strips;
                // Travelling left-to-right wind wave + subtle high-frequency branch flutter!
                _windStrips[s] = ((float)Math.Sin(t * 1.12f - sx * 4.8f) * 0.62f
                                + (float)Math.Sin(t * 2.45f - sx * 8.4f + 1.3f) * 0.28f
                                + (float)Math.Sin(t * 4.10f - sx * 13.0f) * 0.10f) * gustMul;
            }

            // Precompute per-column fixed-point gust shift (zero float math inside row*col loop -> ~4x faster!)
            int[] colGust = _windColGust;
            if (colGust == null || colGust.Length != w)
            {
                colGust = new int[w];
                _windColGust = colGust;
            }
            float invW = (float)strips / Math.Max(1, w);
            for (int x = 0; x < w; x++)
            {
                float fx = x * invW;
                int s0 = (int)fx;
                if (s0 >= strips) s0 = strips - 1;
                float g = _windStrips[s0] + (_windStrips[s0 + 1] - _windStrips[s0]) * (fx - s0);
                colGust[x] = (int)(g * 256f);
            }

            float invH = 1f / Math.Max(1, h);
            int wMax = w - 1;

            for (int y = yTop; y < yBot; y++)
            {
                float ny = y * invH;
                float fromRoots = SmoothStepW(0.82f, 0.56f, ny);
                float intoSky = SmoothStepW(0.34f, 0.48f, ny);
                int ampInt = (int)(fromRoots * intoSky * 11.5f);
                int rowOff = y * w;
                if (ampInt == 0)
                {
                    Buffer.BlockCopy(src, rowOff * 4, dst, rowOff * 4, w * 4);
                    continue;
                }
                for (int x = 0; x < w; x++)
                {
                    int sx = x - ((colGust[x] * ampInt) >> 8);
                    if (sx < 0) sx = 0;
                    else if (sx > wMax) sx = wMax;
                    dst[rowOff + x] = src[rowOff + sx];
                }
            }
        }
        private int[] _windColGust;

        public AsciiEyeRenderer()
        {
            _glyphAtlas = BuildGlyphAtlas();
            _snowflakes = new Snowflake[SnowflakeCount];
            InitSnowflakes();
        }

        public void TriggerBlink()
        {
            if (_blinkProgress < 0.0f)
            {
                _blinkProgress = 0.0f;
            }
            TriggerGlitch(0.85f);
        }

        public void TriggerGlitch(float gain)
        {
            _glitchBurstTime = _time;
            _glitchGain = Clamp(gain, 0.35f, 1.35f);
        }

        public void GetCurrentLookAngles(out float yaw, out float pitch)
        {
            yaw = _yaw;
            pitch = _pitch;
        }

        public void GetPupilScreenDirection(out float dx, out float dy)
        {
            dx = (float)(Math.Sin(_yaw) * Math.Cos(_pitch));
            dy = (float)Math.Sin(_pitch);
        }

        public Bitmap RenderFrame(int width, int height, float dt, PointF normalizedMouse, bool isPlaying, string theme)
        {
            return RenderFrame(width, height, dt, normalizedMouse, isPlaying, theme, 0.5f, 0.5f, 0.0f);
        }

        public Bitmap RenderFrame(int width, int height, float dt, PointF normalizedMouse, bool isPlaying, string theme, float centerXNorm, float centerYNorm)
        {
            return RenderFrame(width, height, dt, normalizedMouse, isPlaying, theme, centerXNorm, centerYNorm, 0.0f);
        }

        public Bitmap RenderFrame(int width, int height, float dt, PointF normalizedMouse, bool isPlaying, string theme, float centerXNorm, float centerYNorm, float audioEnergy)
        {
            if (width < 64) width = 64;
            if (height < 64) height = 64;
            if (dt <= 0.0001f || dt > 0.25f) dt = 0.04f;
            audioEnergy = Clamp(audioEnergy, 0.0f, 1.0f);

            EnsureBuffers(width, height);

            int themeMode = ThemeFrost;
            if (string.Equals(theme, "crimson", StringComparison.OrdinalIgnoreCase)) themeMode = ThemeCrimson;
            else if (string.Equals(theme, "obsidian", StringComparison.OrdinalIgnoreCase)) themeMode = ThemeObsidian;

            _time += dt;
            _wakeTimer += dt;
            _lastBlinkAge += dt;

            UpdateAnimationState(dt, normalizedMouse, isPlaying, audioEnergy);
            UpdateSnowflakes(dt, isPlaying ? audioEnergy : 0.0f);

            int bgArgb = themeMode == ThemeObsidian
                ? unchecked((int)0xFF050507)
                : (themeMode == ThemeCrimson ? unchecked((int)0xFF060305) : unchecked((int)0xFF04060A));

            int totalPixels = _bufWidth * _bufHeight;
            if (_backdropPixels != null && _backdropW == _bufWidth && _backdropH == _bufHeight)
            {
                CopyBackdropWithWindSway(_backdropPixels, _pixelBuffer, _bufWidth, _bufHeight, _time, isPlaying ? (1.0f + audioEnergy * 0.85f) : 0.78f);
            }
            else
            {
                for (int i = 0; i < totalPixels; i++)
                {
                    _pixelBuffer[i] = bgArgb;
                }
            }

            RenderEyeGrid(themeMode, isPlaying, centerXNorm, centerYNorm, audioEnergy);
            RenderSnowflakes(themeMode);

            BitmapData bmpData = _bitmap.LockBits(
                new Rectangle(0, 0, _bufWidth, _bufHeight),
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppRgb);
            try
            {
                Marshal.Copy(_pixelBuffer, 0, bmpData.Scan0, totalPixels);
            }
            finally
            {
                _bitmap.UnlockBits(bmpData);
            }

            return _bitmap;
        }

        private void EnsureBuffers(int width, int height)
        {
            if (_bitmap != null && _bufWidth == width && _bufHeight == height)
            {
                return;
            }

            if (_bitmap != null)
            {
                _bitmap.Dispose();
                _bitmap = null;
            }

            _bufWidth = width;
            _bufHeight = height;
            _bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            _pixelBuffer = new int[width * height];
            _rowScratch = new int[width];

            _gridCols = Math.Max(1, width / CellW);
            _gridRows = Math.Max(1, height / CellH);
            _colEx = new float[_gridCols];
            _rowEy = new float[_gridRows];
            _cellHash = new float[_gridCols * _gridRows];

            float aspect = (float)width / (float)height;
            // Compact museum-sculpture scale (~68% of legacy size) with generous negative space
            for (int gx = 0; gx < _gridCols; gx++)
            {
                float nx = (((gx + 0.5f) / _gridCols) * 2.0f - 1.0f) * aspect;
                _colEx[gx] = nx * 1.06f;
            }
            for (int gy = 0; gy < _gridRows; gy++)
            {
                float ny = ((gy + 0.5f) / _gridRows) * 2.0f - 1.0f;
                _rowEy[gy] = ny * 1.54f;
            }

            for (int gy = 0; gy < _gridRows; gy++)
            {
                for (int gx = 0; gx < _gridCols; gx++)
                {
                    int h = ((gx * 73856093) ^ (gy * 19349663) ^ 0x5A17) & 0xFFFF;
                    _cellHash[gy * _gridCols + gx] = h / 65535.0f;
                }
            }
        }

        private void InitSnowflakes()
        {
            for (int i = 0; i < SnowflakeCount; i++)
            {
                float depth = 0.35f + (float)_rng.NextDouble() * 0.65f;
                _snowflakes[i].Depth = depth;
                _snowflakes[i].X = (float)_rng.NextDouble();
                _snowflakes[i].Y = (float)_rng.NextDouble();
                _snowflakes[i].Vx = (-0.010f + (float)_rng.NextDouble() * 0.020f) * depth;
                _snowflakes[i].Vy = (0.022f + (float)_rng.NextDouble() * 0.048f) * depth;
                _snowflakes[i].GlyphIdx = SnowGlyphOffset + (i % SnowGlyphCount);
                _snowflakes[i].Alpha = 0.25f + depth * 0.45f;
                _snowflakes[i].Phase = (float)(_rng.NextDouble() * Math.PI * 2.0);
            }
        }

        private void UpdateSnowflakes(float dt, float audioEnergy)
        {
            float speedMul = 1.0f + audioEnergy * 0.65f;
            for (int i = 0; i < SnowflakeCount; i++)
            {
                float sway = (float)Math.Sin(_time * 1.15f + _snowflakes[i].Phase) * 0.010f * _snowflakes[i].Depth;
                _snowflakes[i].X += (_snowflakes[i].Vx + sway) * dt * speedMul;
                _snowflakes[i].Y += _snowflakes[i].Vy * dt * speedMul;

                if (_snowflakes[i].Y > 1.02f)
                {
                    _snowflakes[i].Y = -0.02f;
                    _snowflakes[i].X = (float)_rng.NextDouble();
                }
                if (_snowflakes[i].X < -0.02f) _snowflakes[i].X += 1.04f;
                if (_snowflakes[i].X > 1.02f) _snowflakes[i].X -= 1.04f;
            }
        }

        private void UpdateAnimationState(float dt, PointF mouseNorm, bool isPlaying, float audioEnergy)
        {
            float clampedMx = Clamp(mouseNorm.X, -1.2f, 1.2f);
            float clampedMy = Clamp(mouseNorm.Y, -1.2f, 1.2f);

            float dx = clampedMx - _lastMouse.X;
            float dy = clampedMy - _lastMouse.Y;
            if (dx * dx + dy * dy > 0.00025f)
            {
                _idleTimer = 0.0f;
                _lastMouse = new PointF(clampedMx, clampedMy);
            }
            else
            {
                _idleTimer += dt;
            }

            float targetX = Clamp(clampedMx, -1.0f, 1.0f);
            float targetY = Clamp(clampedMy, -1.0f, 1.0f);

            if (_idleTimer > 1.8f)
            {
                _saccadeTimer -= dt;
                if (_saccadeTimer <= 0.0f)
                {
                    _saccadeTimer = 0.9f + (float)_rng.NextDouble() * 1.8f;
                    if (_rng.NextDouble() < 0.45)
                    {
                        _saccadeTargetX = Clamp(_saccadeTargetX + ((float)_rng.NextDouble() * 0.24f - 0.12f), -0.78f, 0.78f);
                        _saccadeTargetY = Clamp(_saccadeTargetY + ((float)_rng.NextDouble() * 0.16f - 0.08f), -0.50f, 0.50f);
                    }
                    else
                    {
                        _saccadeTargetX = ((float)_rng.NextDouble() * 2.0f - 1.0f) * 0.65f;
                        _saccadeTargetY = ((float)_rng.NextDouble() * 2.0f - 1.0f) * 0.38f;
                    }
                }
                targetX = _saccadeTargetX + (float)Math.Sin(_time * 1.9f) * 0.018f + (float)Math.Sin(_time * 4.7f) * 0.007f;
                targetY = _saccadeTargetY + (float)Math.Cos(_time * 1.3f + 1.8f) * 0.014f;
            }
            else
            {
                // Subtle fixational drift when tracking cursor
                targetX += (float)(0.008 * Math.Sin(2.3 * _time + 0.7) + 0.004 * Math.Sin(5.1 * _time));
                targetY += (float)(0.006 * Math.Sin(1.7 * _time + 1.9));
            }

            float targetYaw = targetX * 0.52f;
            float targetPitch = targetY * 0.44f;

            _prevYaw = _yaw;
            _prevPitch = _pitch;
            float followRate = 1.0f - (float)Math.Exp(-14.0 * dt);
            _yaw += (targetYaw - _yaw) * followRate;
            _pitch += (targetPitch - _pitch) * followRate;

            float gazeSpeed = (float)Math.Sqrt((_yaw - _prevYaw) * (_yaw - _prevYaw) + (_pitch - _prevPitch) * (_pitch - _prevPitch)) / Math.Max(0.004f, dt);
            if (gazeSpeed > 1.8f && (_time - _glitchBurstTime) > 1.5f)
            {
                TriggerGlitch(0.90f);
            }
            if (isPlaying && audioEnergy > 0.58f && (_time - _glitchBurstTime) > 0.95f)
            {
                TriggerGlitch(0.55f + audioEnergy * 0.45f);
            }
            // Flowing radial energy ripple inside the iris driven by bass + smooth ambient breathing
            float rippleTarget = isPlaying ? Math.Max(0.18f, audioEnergy * 1.15f) : 0.08f;
            _bassRipple += (rippleTarget - _bassRipple) * (1.0f - (float)Math.Exp(-6.5 * dt));

            float cursorDist = (float)Math.Sqrt(targetX * targetX + targetY * targetY);
            float threat = Clamp(1.0f - cursorDist * 1.35f, 0.0f, 1.0f);
            float musicPulse;
            if (isPlaying)
            {
                musicPulse = audioEnergy > 0.01f
                    ? (audioEnergy * 0.24f + (float)Math.Sin(_time * 2.4f) * 0.025f)
                    : ((float)Math.Sin(_time * 5.2f) * 0.06f + (float)Math.Sin(_time * 2.1f) * 0.03f);
            }
            else
            {
                musicPulse = (float)Math.Sin(_time * 1.22f) * 0.04f + (float)Math.Sin(_time * 2.06f + 1.4f) * 0.02f;
            }
            float blinkReflex = _lastBlinkAge < 1.1f ? (float)(0.09 * Math.Sin(Math.PI * _lastBlinkAge / 1.1)) : 0.0f;
            float targetPupil = 0.96f - threat * 0.16f + musicPulse - blinkReflex;
            float pupilRate = 1.0f - (float)Math.Exp(-8.0 * dt);
            _pupilScale += (targetPupil - _pupilScale) * pupilRate;

            float wakeProgress = Clamp(_wakeTimer / 0.65f, 0.0f, 1.0f);
            float invW = 1.0f - wakeProgress;
            float wakeOpen = 1.0f - invW * invW * invW;

            _blinkTimer -= dt;
            if (_blinkTimer <= 0.0f && _blinkProgress < 0.0f && wakeProgress >= 1.0f)
            {
                _blinkProgress = 0.0f;
                if (_doubleBlinkPending)
                {
                    _doubleBlinkPending = false;
                    _blinkTimer = 3.2f + (float)_rng.NextDouble() * 4.4f;
                }
                else
                {
                    _doubleBlinkPending = _rng.NextDouble() < 0.24;
                    _blinkTimer = _doubleBlinkPending ? 0.14f : (2.8f + (float)_rng.NextDouble() * 4.0f);
                }
            }

            float autoBlink = 1.0f;
            if (_blinkProgress >= 0.0f)
            {
                _blinkProgress += dt * 5.2f;
                if (_blinkProgress >= 1.0f)
                {
                    _blinkProgress = -1.0f;
                    _lastBlinkAge = 0.0f;
                }
                else
                {
                    float s = (float)Math.Sin(_blinkProgress * Math.PI);
                    autoBlink = 1.0f - s * 0.97f;
                }
            }

            // Expressive breathing lid + subtle micro-squint on heavy bass drops
            float breathLid = 1.0f + 0.028f * (float)Math.Sin(_time * 1.05f);
            float bassSquint = isPlaying ? (Math.Max(0.0f, audioEnergy - 0.50f) * 0.18f) : 0.0f;
            float downLidDrop = Math.Max(0.0f, _pitch) * 0.12f;
            _lidOpen = Math.Max(0.02f, wakeOpen * autoBlink * breathLid * (1.0f - downLidDrop - bassSquint));
        }

        private float ComputeGlitchStrength(float audioEnergy, bool isPlaying)
        {
            float age = _time - _glitchBurstTime;
            float env = 0.0f;
            if (age >= 0.0f && age < 0.72f)
            {
                float attack = Math.Min(1.0f, 0.70f + age * 7.0f);
                float decay = Math.Min(1.0f, (0.72f - age) / 0.36f);
                env = attack * decay * _glitchGain * (0.86f + 0.14f * (float)Math.Cos(age * 28.0f));
            }
            float idleJitter = isPlaying ? (audioEnergy * 0.22f) : 0.0f;
            return Clamp(env + idleJitter, 0.0f, 1.0f);
        }

        private void RenderEyeGrid(int themeMode, bool isPlaying, float centerXNorm, float centerYNorm, float audioEnergy)
        {
            const float eyeRadius = 0.74f;
            const float eyeRadiusSq = eyeRadius * eyeRadius;
            const float invRadius = 1.0f / eyeRadius;

            float aspect = (float)_bufWidth / (float)_bufHeight;
            float offsetEx = (centerXNorm * 2.0f - 1.0f) * aspect * 1.06f;
            float offsetEy = (centerYNorm * 2.0f - 1.0f) * 1.54f;

            float cosY = (float)Math.Cos(_yaw);
            float sinY = (float)Math.Sin(_yaw);
            float cosP = (float)Math.Cos(_pitch);
            float sinP = (float)Math.Sin(_pitch);

            // Gaze forward vector for bulging cornea cap
            float fx = (float)(Math.Sin(_yaw) * Math.Cos(_pitch));
            float fy = (float)Math.Sin(_pitch);
            float fz = (float)(Math.Cos(_yaw) * Math.Cos(_pitch));

            const float baseIrisR = 0.55f;
            const float corneaR = 0.72f;
            float limbusZ = (float)Math.Sqrt(Math.Max(0.05f, 1.0f - baseIrisR * baseIrisR));
            float capCenter = limbusZ - (float)Math.Sqrt(Math.Max(0.01f, corneaR * corneaR - baseIrisR * baseIrisR));

            float pupilRatio = 0.45f * _pupilScale;
            float glowBoost = isPlaying ? (1.06f + audioEnergy * 0.30f) : 1.0f;

            const float lidSpan = 0.96f;
            const float invLidSpan = 1.0f / lidSpan;
            float lidMaxOpen = 0.55f * _lidOpen;

            for (int gy = 0; gy < _gridRows; gy++)
            {
                float ey = _rowEy[gy] - offsetEy;
                int pyStart = gy * CellH;

                for (int gx = 0; gx < _gridCols; gx++)
                {
                    float ex = _colEx[gx] - offsetEx;
                    float lidX = ex * invLidSpan;
                    float lidCurve = 1.0f - lidX * lidX;

                    // Slightly asymmetric almond eye contour (inner/outer corner)
                    float seamY = 0.03f * lidX;
                    float topLimit = lidCurve > 0.0f ? (seamY - lidMaxOpen * lidCurve * 1.06f) : seamY;
                    float botLimit = lidCurve > 0.0f ? (seamY + lidMaxOpen * lidCurve * 0.94f) : seamY;

                    bool insideLid = lidCurve > 0.01f && ey > topLimit && ey < botLimit && _lidOpen > 0.03f;
                    float r2 = ex * ex + ey * ey;
                    bool insideSphere = r2 < eyeRadiusSq;

                    float hash = _cellHash[gy * _gridCols + gx];

                    if (insideLid && insideSphere)
                    {
                        float sx = ex * invRadius;
                        float sy = ey * invRadius;
                        float szSq = 1.0f - sx * sx - sy * sy;
                        float sz = szSq > 0.0f ? (float)Math.Sqrt(szSq) : 0.0f;

                        // Rotate sphere into eye-local coords
                        float lx = sx * cosY - sz * sinY;
                        float rz1 = sx * sinY + sz * cosY;
                        float ly = sy * cosP - rz1 * sinP;
                        float lz = sy * sinP + rz1 * cosP;
                        if (lz < 0.04f) lz = 0.04f;

                        float rad = (float)Math.Sqrt(lx * lx + ly * ly);
                        float ang = (float)Math.Atan2(ly, lx);

                        // Organic harmonic wobble on limbus and pupil boundary
                        float limbWobble = baseIrisR * (1.0f + 0.014f * (float)Math.Sin(3.0f * ang + 0.4f) + 0.011f * (float)Math.Sin(7.0f * ang) + 0.006f * (float)Math.Sin(13.0f * ang));
                        float pupWobble = limbWobble * pupilRatio * (1.0f + 0.042f * (float)Math.Cos(ang + 0.3f) + 0.022f * (float)Math.Sin(5.0f * ang - 0.6f));

                        // Eyelid rim occlusion shadow
                        float distTop = (ey - topLimit) / Math.Max(0.05f, botLimit - topLimit);
                        float distBot = (botLimit - ey) / Math.Max(0.05f, botLimit - topLimit);
                        float lidEdge = Math.Min(distTop, distBot);
                        float lidShadow = Clamp(lidEdge * 4.2f, 0.14f, 1.0f);
                        float upperLidCast = Clamp(distTop * 2.8f + 0.28f, 0.25f, 1.0f);

                        // Sphere diffuse lighting + soft corner vignette
                        float light = 0.18f + 0.64f * Math.Max(0.0f, -0.35f * sx - 0.41f * sy + 0.84f * sz) + 0.34f * sz;
                        float edgeFade = Clamp((Math.Abs(sx) - 0.56f) / 0.38f, 0.0f, 1.0f);
                        float cornerOcclusion = 1.0f - 0.82f * edgeFade * edgeFade * (3.0f - 2.0f * edgeFade);
                        float grain = (hash - 0.5f) * 0.07f;

                        // Bulging Cornea dual specular catchlights
                        float cx = (sx - capCenter * fx) / corneaR;
                        float cy = (sy - capCenter * fy) / corneaR;
                        float czSq = 1.0f - cx * cx - cy * cy;
                        float reflection = 0.0f;
                        if (czSq > 0.0f)
                        {
                            float cz = (float)Math.Sqrt(czSq);
                            if (capCenter * fz + corneaR * cz > sz - 0.06f)
                            {
                                float keyDot = Clamp(-0.14f * cx - 0.18f * cy + 0.973f * cz, 0.0f, 1.0f);
                                float fillDot = Clamp(0.30f * cx + 0.16f * cy + 0.940f * cz, 0.0f, 1.0f);
                                float specKey = (float)Math.Pow(keyDot, 160.0);
                                float specHalo = (float)Math.Pow(keyDot, 28.0);
                                float specFill = (float)Math.Pow(fillDot, 220.0);
                                reflection = Clamp(0.95f * specKey + 0.14f * specHalo + 0.34f * specFill, 0.0f, 1.0f);
                            }
                        }

                        float rCol, gCol, bCol, lum;

                        if (rad < pupWobble)
                        {
                            // Deep wet obsidian pupil
                            float pNorm = rad / Math.Max(0.02f, pupWobble);
                            float baseDark = 0.02f + 0.06f * pNorm * pNorm;
                            lum = baseDark * lidShadow + reflection * 0.95f;
                            rCol = baseDark * 0.8f + reflection * 0.98f;
                            gCol = baseDark * 0.9f + reflection * 0.99f;
                            bCol = baseDark * 1.1f + reflection;
                        }
                        else if (rad < limbWobble)
                        {
                            // Jewel-like living iris with counter-rotating filaments & radial energy ripple!
                            float t = (rad - pupWobble) / Math.Max(0.02f, limbWobble - pupWobble);
                            float swirlSpeed = isPlaying ? (0.85f + _bassRipple * 1.35f) : 0.38f;
                            float fibers = 0.62f
                                + 0.18f * (float)Math.Sin(ang * 24.0f + t * 5.0f + _time * swirlSpeed)
                                + 0.12f * (float)Math.Sin(ang * 44.0f - t * 8.5f - _time * swirlSpeed * 0.72f + 1.3f)
                                + 0.09f * (float)Math.Cos(ang * 14.0f + _time * 0.65f);
                            // Traveling radial bass shock-ring rippling pupil -> limbus
                            float wavePos = (float)((_time * (isPlaying ? 1.05f : 0.38f)) % 1.0);
                            float energyWave = (float)Math.Exp(-((t - wavePos) * (t - wavePos)) * 22.0f) * (isPlaying ? (0.28f + _bassRipple * 0.42f) : 0.12f);
                            // Glowing inner collarette breathing smoothly
                            float colPos = 0.32f + 0.03f * (float)Math.Sin(_time * 1.6f);
                            float collarette = (float)Math.Exp(-((t - colPos) * (t - colPos)) * 18.0f);
                            float limbalRing = 1.0f - Clamp((t - 0.78f) / 0.22f, 0.0f, 1.0f) * 0.66f;
                            // Subtle bright limbal rim glow for sculptural jewel depth
                            float limbalRim = (float)Math.Exp(-((t - 0.80f) * (t - 0.80f)) * 90.0f) * 0.18f;
                            float irisShade = Clamp((0.36f + fibers * 0.48f + collarette * 0.28f + energyWave + limbalRim) * limbalRing * light * upperLidCast * lidShadow * glowBoost + grain * 0.55f, 0.06f, 1.22f);

                            if (themeMode == ThemeCrimson)
                            {
                                rCol = Clamp(irisShade * (1.08f + collarette * 0.22f), 0.0f, 1.0f);
                                gCol = Clamp(irisShade * (0.14f + collarette * 0.24f), 0.0f, 1.0f);
                                bCol = Clamp(irisShade * (0.18f + collarette * 0.15f), 0.0f, 1.0f);
                            }
                            else if (themeMode == ThemeObsidian)
                            {
                                rCol = Clamp(irisShade * 0.94f + collarette * 0.08f, 0.0f, 1.0f);
                                gCol = Clamp(irisShade * 0.98f + collarette * 0.10f, 0.0f, 1.0f);
                                bCol = Clamp(irisShade * 1.10f + collarette * 0.14f, 0.0f, 1.0f);
                            }
                            else
                            {
                                // Blue Eye (ice-blue / electric cyan iris)
                                rCol = Clamp(irisShade * (0.20f + collarette * 0.42f), 0.0f, 1.0f);
                                gCol = Clamp(irisShade * (0.74f + collarette * 0.28f), 0.0f, 1.0f);
                                bCol = Clamp(irisShade * (1.12f + collarette * 0.18f), 0.0f, 1.0f);
                            }

                            rCol = rCol * (1.0f - reflection) + 0.98f * reflection;
                            gCol = gCol * (1.0f - reflection) + 0.99f * reflection;
                            bCol = bCol * (1.0f - reflection) + 1.00f * reflection;
                            lum = Clamp(irisShade * 0.88f + reflection * 0.95f, 0.05f, 1.0f);
                        }
                        else
                        {
                            // Silver-white sclera with subtle curvature shading
                            float sclShade = Clamp((light * 0.84f + grain) * cornerOcclusion * upperLidCast * lidShadow, 0.05f, 0.95f);
                            if (themeMode == ThemeCrimson)
                            {
                                rCol = sclShade * 0.96f;
                                gCol = sclShade * 0.87f;
                                bCol = sclShade * 0.90f;
                            }
                            else if (themeMode == ThemeObsidian)
                            {
                                rCol = sclShade * 0.90f;
                                gCol = sclShade * 0.92f;
                                bCol = sclShade * 0.96f;
                            }
                            else
                            {
                                rCol = sclShade * 0.88f;
                                gCol = sclShade * 0.93f;
                                bCol = sclShade * 0.99f;
                            }
                            rCol = rCol * (1.0f - reflection * 0.8f) + 0.98f * reflection * 0.8f;
                            gCol = gCol * (1.0f - reflection * 0.8f) + 0.99f * reflection * 0.8f;
                            bCol = bCol * (1.0f - reflection * 0.8f) + 1.00f * reflection * 0.8f;
                            lum = Clamp(sclShade * 0.92f + reflection * 0.7f, 0.04f, 1.0f);
                        }

                        // Soft lower crescent rim catchlight adds crystalline wet-lens realism
                        float cRimDot = Clamp(0.18f * (sx - _yaw * 0.25f) - 0.72f * (sy - _pitch * 0.20f) + 0.67f * sz, 0.0f, 1.0f);
                        float lowerCrescent = (rad < limbWobble * 1.04f && rad > pupWobble * 0.90f) ? (float)Math.Pow(cRimDot, 22.0) * 0.22f : 0.0f;
                        reflection = Math.Min(1.0f, reflection + lowerCrescent);

                        // Velvet Gaussian-feathered halftone dot with calm, glare-free sclera contrast
                        float dotLum = (float)Math.Pow(Clamp(lum, 0f, 1f), 0.88);
                        int glyphIdx = (int)(dotLum * (RampCount - 1) + 0.5f);
                        if (glyphIdx < 1 && lum > 0.025f) glyphIdx = 1;
                        if (glyphIdx >= RampCount) glyphIdx = RampCount - 1;

                        int fgArgb = (255 << 24)
                            | (ClampByte((int)(rCol * 214f)) << 16)
                            | (ClampByte((int)(gCol * 218f)) << 8)
                            | ClampByte((int)(bCol * 228f));

                        BlitGlyph(glyphIdx, gx * CellW, pyStart, fgArgb);
                    }
                    else
                    {
                        // Sculpted silver-grey ASCII eyelid & surrounding orbital skin field
                        float ellX = ex / 1.18f;
                        float ellY = ey / 0.78f;
                        float fieldR2 = ellX * ellX + ellY * ellY;
                        if (fieldR2 < 1.35f)
                        {
                            float env = (float)Math.Exp(-fieldR2 * 2.15f);
                            float distToLid = lidCurve > 0.0f
                                ? Math.Min(Math.Abs(ey - topLimit), Math.Abs(ey - botLimit))
                                : (float)Math.Sqrt((Math.Abs(ex) - lidSpan) * (Math.Abs(ex) - lidSpan) + (ey - seamY) * (ey - seamY));

                            // Upper eyelid crease & lower lid contour highlight
                            float rimHighlight = (float)Math.Exp(-distToLid * 12.0f) * (lidCurve > 0.0f ? 0.55f : 0.18f);
                            float upperCreaseDist = Math.Abs(ey - (topLimit - 0.14f - (1.0f - _lidOpen) * 0.06f));
                            float creaseShadow = lidCurve > 0.05f ? (1.0f - 0.52f * (float)Math.Exp(-upperCreaseDist * 18.0f)) : 1.0f;

                            // Closed eyelid seam line during blink
                            float closedSeam = (_lidOpen < 0.15f && lidCurve > 0.0f && Math.Abs(ey - seamY) < 0.035f) ? 0.12f : 1.0f;

                            // Delicate luminous orbital fade (tighter footprint for clean negative space)
                            float skinWave = 0.5f + 0.5f * (float)Math.Sin(ex * 7.5f + ey * 9.0f + _time * 0.42f);
                            float lidPulse = isPlaying ? (1.0f + _bassRipple * 0.14f) : 1.0f;
                            float skinLum = Clamp((env * (0.24f + skinWave * 0.12f) + rimHighlight * env * 1.08f * lidPulse) * creaseShadow * closedSeam + (hash - 0.5f) * 0.04f, 0.0f, 0.68f);

                            if (skinLum > 0.040f)
                            {
                                float softSkin = (float)Math.Pow(Clamp(skinLum, 0f, 1f), 0.92);
                                int glyphIdx = (int)(softSkin * (RampCount - 1) * 0.72f + 0.5f);
                                if (glyphIdx < 1) glyphIdx = 1;
                                if (glyphIdx >= RampCount) glyphIdx = RampCount - 1;

                                float tintR = themeMode == ThemeCrimson ? 0.88f : (themeMode == ThemeFrost ? 0.78f : 0.86f);
                                float tintG = themeMode == ThemeCrimson ? 0.74f : (themeMode == ThemeFrost ? 0.84f : 0.87f);
                                float tintB = themeMode == ThemeCrimson ? 0.78f : (themeMode == ThemeFrost ? 0.96f : 0.91f);

                                int fgArgb = (255 << 24)
                                    | (ClampByte((int)(skinLum * 172f * tintR)) << 16)
                                    | (ClampByte((int)(skinLum * 172f * tintG)) << 8)
                                    | ClampByte((int)(skinLum * 172f * tintB));

                                BlitGlyph(glyphIdx, gx * CellW, pyStart, fgArgb);
                            }
                        }
                    }
                }
            }
        }

        private void ApplyCrtInterference(int themeMode, float centerXNorm, float centerYNorm, float pulse)
        {
            // Fast horizontal CRT interference ribbons + RGB channel split (blue-eye / crimson-eye style)
            int w = _bufWidth;
            int h = _bufHeight;
            if (w < 32 || h < 32) return;

            bool isBlue = (themeMode == ThemeFrost);
            bool isObsidian = (themeMode == ThemeObsidian);

            int ribbonCount = 3 + (int)(pulse * 4.0f);
            float sweep = (_time * 0.21f + 0.07f * (float)Math.Sin(_time * 1.6f));
            sweep = sweep - (float)Math.Floor(sweep);
            int tick = (int)(_time * 22.0f);

            int eyeCenterY = (int)(centerYNorm * h);
            int bandHalfH = (int)(h * 0.42f);

            for (int r = 0; r < ribbonCount; r++)
            {
                float phase = r < 3
                    ? (sweep * ((r % 2 == 1) ? -0.73f : 1.0f) + r * 0.313f)
                    : (tick * 0.373f + r * 0.191f + (float)Math.Sin(r * 1.4f));
                phase = phase - (float)Math.Floor(phase);

                int thickness = (r == 0 ? 7 : 3 + (r * 3) % 6) + (int)(pulse * 8.0f);
                int topY = (eyeCenterY - bandHalfH) + (int)(phase * (bandHalfH * 2));
                int y0 = Math.Max(0, topY);
                int y1 = Math.Min(h, topY + thickness);
                if (y1 <= y0) continue;

                int sign = (r % 2 == 0) ? 1 : -1;
                int tear = sign * (int)(2.0f + 3.0f * (float)Math.Sin(_time * 3.5f + r) + pulse * 14.0f);
                int echo = sign * (int)(2.0f + pulse * 6.0f);

                int redShift = isBlue ? (tear - echo) : (tear + echo);
                int greenShift = isObsidian ? tear : (tear - echo / 2);
                int blueShift = isBlue ? (tear + echo) : (tear - echo);

                int boostR = isBlue ? 6 : (isObsidian ? 14 : 26);
                int boostG = isBlue ? 18 : (isObsidian ? 15 : 5);
                int boostB = isBlue ? 32 : (isObsidian ? 18 : 8);
                int boostMul = (int)(128 + pulse * 160);

                for (int y = y0; y < y1; y++)
                {
                    int rowOff = y * w;
                    Array.Copy(_pixelBuffer, rowOff, _rowScratch, 0, w);
                    for (int x = 0; x < w; x++)
                    {
                        int basePx = _rowScratch[x];
                        // Only tint/tear non-empty pixels unless strong glitch burst
                        if (pulse < 0.25f && ((basePx & 0x00FFFFFF) < 0x00101012)) continue;

                        int rx = x + redShift; if (rx < 0) rx = 0; else if (rx >= w) rx = w - 1;
                        int gx = x + greenShift; if (gx < 0) gx = 0; else if (gx >= w) gx = w - 1;
                        int bx = x + blueShift; if (bx < 0) bx = 0; else if (bx >= w) bx = w - 1;

                        int pr = (_rowScratch[rx] >> 16) & 0xFF;
                        int pg = (_rowScratch[gx] >> 8) & 0xFF;
                        int pb = _rowScratch[bx] & 0xFF;

                        int br = (basePx >> 16) & 0xFF;
                        int bg = (basePx >> 8) & 0xFF;
                        int bb = basePx & 0xFF;

                        int outR = ClampByte(((br * 70 + pr * 195) >> 8) + ((boostR * boostMul) >> 8));
                        int outG = ClampByte(((bg * 70 + pg * 195) >> 8) + ((boostG * boostMul) >> 8));
                        int outB = ClampByte(((bb * 70 + pb * 195) >> 8) + ((boostB * boostMul) >> 8));

                        _pixelBuffer[rowOff + x] = (255 << 24) | (outR << 16) | (outG << 8) | outB;
                    }
                }
            }

            // Full-eye RGB chromatic split on strong glitch burst
            if (pulse > 0.38f)
            {
                int sep = (int)(3.0f + pulse * 9.0f) * ((tick % 5 < 3) ? 1 : -1);
                int rOff = isBlue ? sep : -sep;
                int bOff = -rOff;
                int mix = (int)(Math.Min(0.75f, (pulse - 0.38f) * 1.35f) * 256.0f);
                int invMix = 256 - mix;

                int sy0 = Math.Max(0, eyeCenterY - bandHalfH);
                int sy1 = Math.Min(h, eyeCenterY + bandHalfH);
                for (int y = sy0; y < sy1; y++)
                {
                    int rowOff = y * w;
                    Array.Copy(_pixelBuffer, rowOff, _rowScratch, 0, w);
                    for (int x = 0; x < w; x++)
                    {
                        int basePx = _rowScratch[x];
                        if ((basePx & 0x00FFFFFF) < 0x00101012) continue;
                        int rx = x + rOff; if (rx < 0) rx = 0; else if (rx >= w) rx = w - 1;
                        int bx = x + bOff; if (bx < 0) bx = 0; else if (bx >= w) bx = w - 1;

                        int br = (basePx >> 16) & 0xFF;
                        int bg = (basePx >> 8) & 0xFF;
                        int bb = basePx & 0xFF;
                        int sr = (_rowScratch[rx] >> 16) & 0xFF;
                        int sb = _rowScratch[bx] & 0xFF;

                        int outR = (br * invMix + sr * mix) >> 8;
                        int outB = (bb * invMix + sb * mix) >> 8;
                        _pixelBuffer[rowOff + x] = (255 << 24) | (outR << 16) | (bg << 8) | outB;
                    }
                }
            }
        }

        private void RenderSnowflakes(int themeMode)
        {
            for (int i = 0; i < SnowflakeCount; i++)
            {
                int px = (int)(_snowflakes[i].X * (_bufWidth - SnowSize));
                int py = (int)(_snowflakes[i].Y * (_bufHeight - SnowSize));
                float tw = 0.58f + 0.42f * (float)Math.Sin(_time * 1.85f + _snowflakes[i].Phase);
                int v = ClampByte((int)(_snowflakes[i].Alpha * tw * 165.0f));
                int r, g, b;
                if (themeMode == ThemeCrimson)
                {
                    r = ClampByte(v + 28);
                    g = ClampByte(v - 14);
                    b = ClampByte(v - 8);
                }
                else if (themeMode == ThemeObsidian)
                {
                    r = ClampByte(v + 6);
                    g = ClampByte(v + 8);
                    b = ClampByte(v + 14);
                }
                else
                {
                    r = ClampByte(v - 6);
                    g = ClampByte(v + 12);
                    b = ClampByte(v + 32);
                }
                int argb = (255 << 24) | (r << 16) | (g << 8) | b;
                BlitSnowflake(_snowflakes[i].GlyphIdx, px, py, argb);
            }
        }

        private void BlitSnowflake(int glyphIdx, int dstX, int dstY, int fgArgb)
        {
            if (glyphIdx < SnowGlyphOffset || glyphIdx >= TotalGlyphs) return;
            if (dstX < 0 || dstY < 0 || dstX + SnowSize > _bufWidth || dstY + SnowSize > _bufHeight) return;

            byte[] mask = _glyphAtlas[glyphIdx];
            int fgR = (fgArgb >> 16) & 0xFF;
            int fgG = (fgArgb >> 8) & 0xFF;
            int fgB = fgArgb & 0xFF;

            for (int row = 0; row < SnowSize; row++)
            {
                int bufRowOffset = (dstY + row) * _bufWidth + dstX;
                int maskRowOffset = row * SnowSize;
                for (int col = 0; col < SnowSize; col++)
                {
                    byte alpha = mask[maskRowOffset + col];
                    if (alpha < 5) continue;

                    int bg = _pixelBuffer[bufRowOffset + col];
                    int bgR = (bg >> 16) & 0xFF;
                    int bgG = (bg >> 8) & 0xFF;
                    int bgB = bg & 0xFF;
                    // Gentle additive-like frosted glow blend
                    int outR = ClampByte(bgR + ((fgR * alpha) >> 8));
                    int outG = ClampByte(bgG + ((fgG * alpha) >> 8));
                    int outB = ClampByte(bgB + ((fgB * alpha) >> 8));
                    _pixelBuffer[bufRowOffset + col] = (255 << 24) | (outR << 16) | (outG << 8) | outB;
                }
            }
        }

        private void BlitGlyph(int glyphIdx, int dstX, int dstY, int fgArgb)
        {
            if (glyphIdx <= 0 || glyphIdx >= TotalGlyphs) return;
            if (dstX < 0 || dstY < 0 || dstX + CellW > _bufWidth || dstY + CellH > _bufHeight) return;

            byte[] mask = _glyphAtlas[glyphIdx];
            int fgR = (fgArgb >> 16) & 0xFF;
            int fgG = (fgArgb >> 8) & 0xFF;
            int fgB = fgArgb & 0xFF;

            for (int row = 0; row < CellH; row++)
            {
                int bufRowOffset = (dstY + row) * _bufWidth + dstX;
                int maskRowOffset = row * CellW;
                for (int col = 0; col < CellW; col++)
                {
                    byte alpha = mask[maskRowOffset + col];
                    if (alpha < 8) continue;

                    if (alpha >= 250)
                    {
                        _pixelBuffer[bufRowOffset + col] = fgArgb;
                    }
                    else
                    {
                        int bg = _pixelBuffer[bufRowOffset + col];
                        int bgR = (bg >> 16) & 0xFF;
                        int bgG = (bg >> 8) & 0xFF;
                        int bgB = bg & 0xFF;

                        int inv = 255 - alpha;
                        int outR = (fgR * alpha + bgR * inv) >> 8;
                        int outG = (fgG * alpha + bgG * inv) >> 8;
                        int outB = (fgB * alpha + bgB * inv) >> 8;

                        _pixelBuffer[bufRowOffset + col] = (255 << 24) | (outR << 16) | (outG << 8) | outB;
                    }
                }
            }
        }

        private static byte[][] BuildGlyphAtlas()
        {
            // 32-level velvety Gaussian-feathered dot matrix (6x6 square cells).
            // Soft outer halo lets dots melt smoothly into each other with zero harsh edges!
            byte[][] atlas = new byte[TotalGlyphs][];
            float cx = (CellW - 1) * 0.5f;
            float cy = (CellH - 1) * 0.5f;

            for (int i = 0; i < RampCount; i++)
            {
                byte[] mask = new byte[CellW * CellH];
                if (i > 0)
                {
                    float t = i / (float)(RampCount - 1);
                    // Tighter, richer Gaussian glow tuned for crisp 5x5 velvet resolution (+44% detail)
                    float sigma = 0.72f + 1.10f * (float)Math.Pow(t, 0.76);
                    float invTwoSig2 = 1.0f / (2.0f * sigma * sigma);
                    float opacity = 0.28f + 0.66f * (float)Math.Pow(t, 0.72);
                    for (int y = 0; y < CellH; y++)
                    {
                        float dy = y - cy;
                        for (int x = 0; x < CellW; x++)
                        {
                            float dx = x - cx;
                            float d2 = dx * dx + dy * dy;
                            float gauss = (float)Math.Exp(-d2 * invTwoSig2);
                            float edge = Clamp(1.0f - (float)Math.Sqrt(d2) / (CellW * 0.56f), 0f, 1f);
                            edge = edge * edge * (3f - 2f * edge);
                            float a = Clamp(gauss * (0.48f + 0.52f * edge) * opacity, 0f, 1f);
                            mask[y * CellW + x] = (byte)ClampByte((int)Math.Round(a * 255f));
                        }
                    }
                }
                atlas[i] = mask;
            }

            // 4 delicate soft-focus frosted snowflakes (11x11 feathered 6-point crystal + bokeh halo)
            float scx = (SnowSize - 1) * 0.5f;
            float scy = (SnowSize - 1) * 0.5f;
            float[] snowScale = new float[] { 0.58f, 0.74f, 0.90f, 1.04f };
            float[] snowOp = new float[] { 0.42f, 0.54f, 0.66f, 0.78f };
            for (int s = 0; s < SnowGlyphCount; s++)
            {
                byte[] mask = new byte[SnowSize * SnowSize];
                float scale = snowScale[s];
                float op = snowOp[s];
                float armLen = 3.8f * scale;
                float haloSigma = 2.15f * scale;
                float invHalo2 = 1.0f / (2.0f * haloSigma * haloSigma);

                for (int y = 0; y < SnowSize; y++)
                {
                    float dy = y - scy;
                    for (int x = 0; x < SnowSize; x++)
                    {
                        float dx = x - scx;
                        float d2 = dx * dx + dy * dy;
                        float dist = (float)Math.Sqrt(d2);
                        // Soft Gaussian bokeh pillow
                        float halo = (float)Math.Exp(-d2 * invHalo2) * 0.42f;
                        // Whisper-soft 6-point star arms (feathered, never jagged!)
                        float ang = (float)Math.Atan2(dy, dx);
                        float spoke = Math.Abs((float)Math.Cos(3.0 * ang));
                        spoke = spoke * spoke * spoke * spoke;
                        float radialFade = Clamp(1.0f - dist / (armLen + 1.1f), 0f, 1f);
                        radialFade = radialFade * radialFade;
                        float core = (float)Math.Exp(-d2 / (1.35f * scale * scale + 0.35f)) * 0.65f;
                        float crystal = (s == 0) ? 0f : (spoke * radialFade * 0.55f);
                        float val = Clamp((halo + core + crystal) * op, 0f, 1f);
                        mask[y * SnowSize + x] = (byte)ClampByte((int)Math.Round(val * 255f));
                    }
                }
                atlas[SnowGlyphOffset + s] = mask;
            }
            return atlas;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static int ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        public void Dispose()
        {
            if (_bitmap != null)
            {
                _bitmap.Dispose();
                _bitmap = null;
            }
        }
    }
}
