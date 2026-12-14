// Assets/Scripts/Focus/FocusLiquidSimulation.cs
using UnityEngine;

/// <summary>
/// Реалистичный zero-GC 2D-решатель и процедурный рендерер жидкости для вертикальной шкалы ячеек:
/// - Подача струи сверху и гравитационное падение через пустые камеры (аналитические метаболы + спекуляр)
/// - Поверхностные волны (1D shallow-water уравнение с сохранением объёма и капиллярным мениском у стенок)
/// - Инерционное перекатывание (sloshing) от движения, прыжков, рывков и парирования игрока
/// - Брызги (crown splash), всплывающие пузырьки воздуха, каустики и поглощение света по глубине (Beer-Lambert)
/// - Фазовый переход цвета #C9FF00 -> #FFE478 при полном заполнении ячейки и каскадный сброс при трате нижних ячеек
/// </summary>
public class FocusLiquidSimulation
{
    public const int MaxSupportedCells = 16;
    private const int WaveCols = 48;
    private const int MaxStreamDrops = 96;
    private const int MaxSplashDrops = 48;
    private const int MaxBubbles = 48;
    private readonly float[] _readyPulse = new float[MaxSupportedCells];

    private struct StreamDrop
    {
        public bool active;
        public float x;
        public float y;
        public float vx;
        public float vy;
        public float radius;
        public float volume;
        public bool isCascade;
    }

    private struct SplashDrop
    {
        public bool active;
        public int cell;
        public float lx;
        public float ly;
        public float vx;
        public float vy;
        public float radius;
        public float life;
        public float maxLife;
        public bool isReady;
    }

    private struct Bubble
    {
        public bool active;
        public int cell;
        public float lx;
        public float ly;
        public float radius;
        public float speed;
        public float phase;
    }

    public int CellCount { get; private set; } = 6;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int CellPixelSize { get; private set; } = 48;
    public int BorderPixelSize { get; private set; } = 7;
    public int DividerPixelSize { get; private set; } = 6;
    public Texture2D Texture => _texture;

    public Color PouringColor { get; set; } = new Color(201f / 255f, 1f, 0f, 1f);      // #C9FF00
    public Color ReadyCellColor { get; set; } = new Color(1f, 228f / 255f, 120f / 255f, 1f); // #FFE478
    public Color FrameColor { get; set; } = new Color(4f / 255f, 4f / 255f, 6f / 255f, 1f);
    public Color EmptyChamberColor { get; set; } = new Color(0.055f, 0.065f, 0.085f, 0.90f);

    private Texture2D _texture;
    private Color32[] _pixels;

    private readonly float[] _visualFill = new float[MaxSupportedCells];
    private readonly float[] _purplePhase = new float[MaxSupportedCells];
    private readonly float[] _completeFlash = new float[MaxSupportedCells];
    private readonly float[] _consumeFlash = new float[MaxSupportedCells];
    private readonly float[] _insufficientFlash = new float[MaxSupportedCells];
    private readonly float[,] _waveH = new float[MaxSupportedCells, WaveCols];
    private readonly float[,] _waveV = new float[MaxSupportedCells, WaveCols];

    private readonly StreamDrop[] _streamDrops = new StreamDrop[MaxStreamDrops];
    private readonly SplashDrop[] _splashes = new SplashDrop[MaxSplashDrops];
    private readonly Bubble[] _bubbles = new Bubble[MaxBubbles];

    // Активные метаболы кадра для быстрого прохода по строкам Y
    private readonly int[] _activeDropIndices = new int[MaxStreamDrops];
    private readonly float[] _dropMinY = new float[MaxStreamDrops];
    private readonly float[] _dropMaxY = new float[MaxStreamDrops];
    private readonly float[] _dropMinX = new float[MaxStreamDrops];
    private readonly float[] _dropMaxX = new float[MaxStreamDrops];
    private int _activeDropCount;

    private float _unitsPerCell = 100f;
    private float _logicalTargetUnits;
    private float _pendingSpoutUnits;
    private float _spoutEmitAccumulator;
    private float _time;
    private float _sloshImpulseX;
    private float _sloshImpulseY;
    private float _lastReconcileTimer;
    private uint _rngState = 0x9E3779B9u;

    private bool _isAiming;
    private int _aimCellIndex = -1;
    private float _aimRemaining01 = 1f;

    public FocusLiquidSimulation(int initialCells = 6, float unitsPerCell = 100f)
    {
        _unitsPerCell = Mathf.Max(10f, unitsPerCell);
        RebuildTextureLayout(initialCells);
    }

    public void SetCellCount(int newCount)
    {
        int clamped = Mathf.Clamp(newCount, 1, MaxSupportedCells);
        if (clamped == CellCount && _texture != null) return;

        int oldHeight = Height;
        RebuildTextureLayout(clamped);

        // Обнуляем ячейки выше нового максимума, сохраняя нижние
        for (int c = CellCount; c < MaxSupportedCells; c++)
        {
            _visualFill[c] = 0f;
            _purplePhase[c] = 0f;
            _completeFlash[c] = 0f;
            _consumeFlash[c] = 0f;
            _insufficientFlash[c] = 0f;
        }

        // Корректируем летящие капли по высоте
        if (oldHeight > 0 && Height != oldHeight)
        {
            float scaleY = Height / (float)oldHeight;
            for (int i = 0; i < MaxStreamDrops; i++)
            {
                if (_streamDrops[i].active)
                {
                    _streamDrops[i].y *= scaleY;
                    _streamDrops[i].x = Mathf.Clamp(_streamDrops[i].x, BorderPixelSize + 2f, Width - BorderPixelSize - 2f);
                }
            }
        }
    }

    private void RebuildTextureLayout(int cellCount)
    {
        CellCount = Mathf.Clamp(cellCount, 1, MaxSupportedCells);
        CellPixelSize = CellCount <= 7 ? 48 : Mathf.Clamp(336 / CellCount, 26, 48);
        BorderPixelSize = Mathf.Max(5, Mathf.RoundToInt(CellPixelSize * 0.145f));
        DividerPixelSize = Mathf.Max(4, Mathf.RoundToInt(CellPixelSize * 0.125f));

        Width = BorderPixelSize * 2 + CellPixelSize;
        Height = BorderPixelSize * 2 + CellCount * CellPixelSize + Mathf.Max(0, CellCount - 1) * DividerPixelSize;

        if (_texture == null || _texture.width != Width || _texture.height != Height)
        {
            if (_texture != null)
            {
                if (Application.isPlaying) Object.Destroy(_texture);
                else Object.DestroyImmediate(_texture);
            }

            _texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "FocusLiquidGaugeTex",
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _pixels = new Color32[Width * Height];
        }
    }

    public void Dispose()
    {
        if (_texture != null)
        {
            if (Application.isPlaying) Object.Destroy(_texture);
            else Object.DestroyImmediate(_texture);
            _texture = null;
        }
    }

    public void SnapToLogicalUnits(float totalUnits, float unitsPerCell)
    {
        _unitsPerCell = Mathf.Max(10f, unitsPerCell);
        _logicalTargetUnits = Mathf.Clamp(totalUnits, 0f, CellCount * _unitsPerCell);
        _pendingSpoutUnits = 0f;
        _spoutEmitAccumulator = 0f;

        for (int i = 0; i < MaxStreamDrops; i++) _streamDrops[i].active = false;
        for (int i = 0; i < MaxSplashDrops; i++) _splashes[i].active = false;
        for (int i = 0; i < MaxBubbles; i++) _bubbles[i].active = false;

        float rem = _logicalTargetUnits;
        for (int c = 0; c < MaxSupportedCells; c++)
        {
            if (c < CellCount)
            {
                float fill = Mathf.Clamp01(rem / _unitsPerCell);
                _visualFill[c] = fill;
                _purplePhase[c] = fill >= 0.999f ? 1f : 0f;
                rem = Mathf.Max(0f, rem - _unitsPerCell);
            }
            else
            {
                _visualFill[c] = 0f;
                _purplePhase[c] = 0f;
            }

            _completeFlash[c] = 0f;
            _consumeFlash[c] = 0f;
            _insufficientFlash[c] = 0f;
            for (int col = 0; col < WaveCols; col++)
            {
                _waveH[c, col] = 0f;
                _waveV[c, col] = 0f;
            }
        }
    }

    public void EnqueueTopPour(float addedUnits, float logicalTotalUnits, float unitsPerCell)
    {
        _unitsPerCell = Mathf.Max(10f, unitsPerCell);
        _logicalTargetUnits = Mathf.Clamp(logicalTotalUnits, 0f, CellCount * _unitsPerCell);
        if (addedUnits <= 0.001f) return;

        _pendingSpoutUnits += addedUnits;
    }

    public void SyncLogicalTarget(float logicalTotalUnits, float unitsPerCell, bool cellsConsumed)
    {
        _unitsPerCell = Mathf.Max(10f, unitsPerCell);
        _logicalTargetUnits = Mathf.Clamp(logicalTotalUnits, 0f, CellCount * _unitsPerCell);

        if (!cellsConsumed) return;

        // Подсчитаем текущую визуальную массу и отделим целые ячейки от частичной #C9FF00 жидкости сверху
        int targetFilled = Mathf.FloorToInt((_logicalTargetUnits + 0.001f) / _unitsPerCell);
        float targetPartial = Mathf.Clamp01((_logicalTargetUnits - targetFilled * _unitsPerCell) / _unitsPerCell);

        int oldFilled = 0;
        float oldPartial = 0f;
        int oldPartialCell = -1;
        for (int c = 0; c < CellCount; c++)
        {
            if (_visualFill[c] >= 0.999f)
            {
                oldFilled++;
            }
            else if (_visualFill[c] > 0.005f)
            {
                oldPartial = _visualFill[c];
                oldPartialCell = c;
                break;
            }
        }

        // Если была частичная жидкость выше и нижние ячейки потратили — сбрасываем её сверху вниз как каскадную струю!
        for (int c = 0; c < CellCount; c++)
        {
            if (c < targetFilled)
            {
                if (_visualFill[c] < 0.999f)
                {
                    _visualFill[c] = 1f;
                    _purplePhase[c] = 1f;
                }
            }
            else
            {
                if (_visualFill[c] >= 0.999f)
                {
                    _consumeFlash[c] = 1f;
                }
                _visualFill[c] = 0f;
                _purplePhase[c] = 0f;
            }
        }

        if (oldPartialCell > targetFilled && oldPartial > 0.01f)
        {
            // Частичная жидкость каскадом падает из oldPartialCell вниз в targetFilled
            float cascadeUnits = Mathf.Min(oldPartial, targetPartial > 0.001f ? targetPartial : oldPartial) * _unitsPerCell;
            SpawnCascadePour(oldPartialCell, cascadeUnits);
        }
        else if (targetFilled < CellCount && targetPartial > 0.001f)
        {
            _visualFill[targetFilled] = targetPartial;
            _purplePhase[targetFilled] = 0f;
            ApplyImpactWave(targetFilled, 0.5f, -3.2f, 2.5f);
        }

    }

    public void AddInertialSlosh(float accelX, float accelY)
    {
        _sloshImpulseX = Mathf.Clamp(_sloshImpulseX + accelX, -32f, 32f);
        _sloshImpulseY = Mathf.Clamp(_sloshImpulseY + accelY, -24f, 24f);
    }

    public void SetAimReservation(bool isAiming, int topReadyCellIndex, float aimRemaining01)
    {
        _isAiming = isAiming;
        _aimCellIndex = topReadyCellIndex;
        _aimRemaining01 = Mathf.Clamp01(aimRemaining01);
    }

    public void TriggerInsufficientCellsFlash(int requiredCells)
    {
        int toFlash = Mathf.Clamp(requiredCells, 1, CellCount);
        for (int c = 0; c < toFlash; c++)
        {
            _insufficientFlash[c] = 1f;
        }
    }

    public void StepAndRender(float unscaledDt)
    {
        if (_texture == null || _pixels == null) RebuildTextureLayout(CellCount);

        float clampedDt = Mathf.Clamp(unscaledDt, 0.0005f, 0.033f);
        _time += clampedDt;

        const int subSteps = 2;
        float subDt = clampedDt / subSteps;
        for (int s = 0; s < subSteps; s++)
        {
            StepPhysics(subDt);
        }

        RenderToPixels();
        _texture.SetPixels32(_pixels);
        _texture.Apply(false, false);
    }

    private void StepPhysics(float dt)
    {
        // 1. Подача струи из верхнего горлышка
        EmitSpoutDrops(dt);

        // 2. Инерционное перекатывание воды от движения персонажа
        ApplyInertialForces(dt);

        // 3. Обновление падающих метаболов струи
        StepStreamDrops(dt);

        // 4. Обновление волн, брызг, пузырьков и фазовых переходов в каждой ячейке
        StepCellWavesAndTransitions(dt);
        StepSplashDrops(dt);
        StepBubbles(dt);

        // 5. Плавное сведение визуального уровня с логическим, когда все капли уже долетели
        ReconcileIdleVolume(dt);
    }

    private void EmitSpoutDrops(float dt)
    {
        if (_pendingSpoutUnits <= 0.001f)
        {
            _spoutEmitAccumulator = 0f;
            return;
        }

        // Интенсивный, но читаемый поток воды сверху (примерно 1 ячейка за 0.35-0.45 сек)
        float pourRate = Mathf.Clamp(240f + _pendingSpoutUnits * 1.6f, 220f, 520f);
        float emitAmount = Mathf.Min(_pendingSpoutUnits, pourRate * dt);
        _pendingSpoutUnits -= emitAmount;
        _spoutEmitAccumulator += emitAmount;

        float nozzleX = Width * 0.5f + Mathf.Sin(_time * 19f) * 1.1f;
        float nozzleY = Height - BorderPixelSize * 0.30f;

        // Рождаем цепочку перекрывающихся метаболов, формирующих сплошную струю сверху с каплями на хвосте
        const float dropUnit = 6.5f;
        while (_spoutEmitAccumulator >= dropUnit || (_pendingSpoutUnits <= 0.001f && _spoutEmitAccumulator > 0.05f))
        {
            float vol = _spoutEmitAccumulator >= dropUnit ? dropUnit : _spoutEmitAccumulator;
            _spoutEmitAccumulator -= vol;

            float radiusScale = Mathf.Clamp(vol / dropUnit, 0.55f, 1.15f);
            float baseR = CellPixelSize * 0.095f * radiusScale;
            float jitterX = NextRange(-1.2f, 1.2f);
            float startVy = -NextRange(75f, 105f);

            SpawnStreamDrop(
                x: nozzleX + jitterX,
                y: nozzleY,
                vx: NextRange(-10f, 10f),
                vy: startVy,
                radius: Mathf.Max(2.2f, baseR),
                volume: vol,
                isCascade: false);

            if (_spoutEmitAccumulator < dropUnit && _pendingSpoutUnits > 0.001f) break;
        }
    }

    private void SpawnCascadePour(int sourceCellIndex, float cascadeUnits)
    {
        if (cascadeUnits <= 0.01f) return;

        float startY = GetCellBottomY(sourceCellIndex) + CellPixelSize * 0.25f;
        int chunks = Mathf.Clamp(Mathf.CeilToInt(cascadeUnits / 8f), 4, 16);
        float volPerChunk = cascadeUnits / chunks;
        float centerX = Width * 0.5f;

        for (int i = 0; i < chunks; i++)
        {
            float spread = (i / (float)Mathf.Max(1, chunks - 1) - 0.5f) * (CellPixelSize * 0.45f);
            SpawnStreamDrop(
                x: centerX + spread,
                y: startY + NextRange(-2f, 6f),
                vx: NextRange(-18f, 18f),
                vy: -NextRange(30f, 80f),
                radius: Mathf.Max(2.2f, CellPixelSize * 0.095f),
                volume: volPerChunk,
                isCascade: true);
        }
    }

    private void SpawnStreamDrop(float x, float y, float vx, float vy, float radius, float volume, bool isCascade)
    {
        for (int i = 0; i < MaxStreamDrops; i++)
        {
            if (!_streamDrops[i].active)
            {
                _streamDrops[i] = new StreamDrop
                {
                    active = true,
                    x = x,
                    y = y,
                    vx = vx,
                    vy = vy,
                    radius = radius,
                    volume = volume,
                    isCascade = isCascade
                };
                return;
            }
        }

        // Если пул полон — вливаем объём в самую старую активную каплю, чтобы масса не терялась
        _streamDrops[0].volume += volume;
    }

    private void ApplyInertialForces(float dt)
    {
        if (Mathf.Abs(_sloshImpulseX) < 0.01f && Mathf.Abs(_sloshImpulseY) < 0.01f)
        {
            _sloshImpulseX = 0f;
            _sloshImpulseY = 0f;
            return;
        }

        float fx = _sloshImpulseX;
        float fy = _sloshImpulseY;
        _sloshImpulseX = Mathf.Lerp(_sloshImpulseX, 0f, dt * 14f);
        _sloshImpulseY = Mathf.Lerp(_sloshImpulseY, 0f, dt * 14f);

        for (int c = 0; c < CellCount; c++)
        {
            if (_visualFill[c] <= 0.02f) continue;
            // Частично заполненная ячейка плещется сильнее, полная — едва заметно на границе
            float mobility = _visualFill[c] >= 0.99f ? 0.14f : 1.0f;

            for (int col = 0; col < WaveCols; col++)
            {
                float normX = (col / (float)(WaveCols - 1)) - 0.5f; // -0.5..+0.5
                _waveV[c, col] += (-normX * fx * 3.8f + (Mathf.Abs(normX) - 0.25f) * fy * 0.9f) * mobility * dt * 20f;
            }
        }
    }

    private void StepStreamDrops(float dt)
    {
        const float gravity = 860f;
        float minInnerX = BorderPixelSize + 2.5f;
        float maxInnerX = Width - BorderPixelSize - 2.5f;

        for (int i = 0; i < MaxStreamDrops; i++)
        {
            if (!_streamDrops[i].active) continue;

            ref StreamDrop d = ref _streamDrops[i];
            d.vy = Mathf.Max(-620f, d.vy - gravity * dt);
            d.x += d.vx * dt;
            d.y += d.vy * dt;

            if (d.x < minInnerX)
            {
                d.x = minInnerX;
                d.vx = Mathf.Abs(d.vx) * 0.4f;
            }
            else if (d.x > maxInnerX)
            {
                d.x = maxInnerX;
                d.vx = -Mathf.Abs(d.vx) * 0.4f;
            }

            int target = FindLowestNonFullCell();
            if (target < 0)
            {
                // Все ячейки уже полностью заполнены
                d.active = false;
                continue;
            }

            float cellBottom = GetCellBottomY(target);
            float surfaceY = cellBottom + _visualFill[target] * CellPixelSize;

            if (d.y <= surfaceY + 1.5f)
            {
                float impactSpeed01 = Mathf.Clamp01(Mathf.Abs(d.vy) / 360f);
                float impactNormX = Mathf.Clamp01((d.x - BorderPixelSize) / Mathf.Max(1f, CellPixelSize));

                AddFluidVolumeToCell(target, d.volume, impactNormX, impactSpeed01);
                d.active = false;
            }
        }
    }

    private int FindLowestNonFullCell()
    {
        for (int c = 0; c < CellCount; c++)
        {
            if (_visualFill[c] < 0.9995f) return c;
        }
        return -1;
    }

    private void AddFluidVolumeToCell(int cell, float volumeUnits, float normX, float impactSpeed01)
    {
        if (cell < 0 || cell >= CellCount || volumeUnits <= 0f) return;

        float prevFill = _visualFill[cell];
        float addFill = volumeUnits / _unitsPerCell;
        float newFill = prevFill + addFill;

        if (newFill >= 1.0f)
        {
            float overflowUnits = (newFill - 1.0f) * _unitsPerCell;
            _visualFill[cell] = 1.0f;
            _completeFlash[cell] = 1.0f;
            ApplyImpactWave(cell, normX, -1.6f * (0.4f + impactSpeed01), 1.4f);

            if (overflowUnits > 0.01f && cell + 1 < CellCount)
            {
                AddFluidVolumeToCell(cell + 1, overflowUnits, normX, impactSpeed01 * 0.5f);
            }
        }
        else
        {
            _visualFill[cell] = newFill;
            float waveStrength = Mathf.Lerp(1.6f, 4.4f, impactSpeed01);
            ApplyImpactWave(cell, normX, -waveStrength, Mathf.Lerp(1.8f, 3.4f, impactSpeed01));

            // Рождаем брызги (Crown Splash) и пузырьки при попадании заметной капли
            if (Next01() < 0.42f)
            {
                SpawnSplash(cell, normX * CellPixelSize, newFill * CellPixelSize + 1.5f, impactSpeed01, isReady: false);
            }
            if (newFill > 0.14f && Next01() < 0.48f)
            {
                SpawnBubble(cell, normX * CellPixelSize, Mathf.Max(2f, newFill * CellPixelSize - 3f));
            }
        }
    }

    private void ApplyImpactWave(int cell, float normX, float centerVel, float radiusCols)
    {
        if (cell < 0 || cell >= CellCount) return;
        float centerCol = Mathf.Clamp(normX * (WaveCols - 1), 1f, WaveCols - 2);

        for (int col = 0; col < WaveCols; col++)
        {
            float dist = Mathf.Abs(col - centerCol);
            if (dist <= radiusCols * 2.2f)
            {
                // Мексиканская шляпа: центр проседает вниз, края поднимаются вверх
                float u = dist / Mathf.Max(0.5f, radiusCols);
                float impulse = centerVel * (1f - u * u) * Mathf.Exp(-0.5f * u * u);
                _waveV[cell, col] += impulse * 18f;
            }
        }
    }

    private void SpawnSplash(int cell, float lx, float ly, float energy01, bool isReady)
    {
        int count = energy01 > 0.55f ? 2 : 1;
        for (int k = 0; k < count; k++)
        {
            for (int i = 0; i < MaxSplashDrops; i++)
            {
                if (!_splashes[i].active)
                {
                    float side = Next01() < 0.5f ? -1f : 1f;
                    _splashes[i] = new SplashDrop
                    {
                        active = true,
                        cell = cell,
                        lx = Mathf.Clamp(lx + NextRange(-2f, 2f), 2f, CellPixelSize - 2f),
                        ly = Mathf.Clamp(ly, 2f, CellPixelSize - 2f),
                        vx = side * NextRange(24f, 68f) * (0.6f + 0.6f * energy01),
                        vy = NextRange(48f, 118f) * (0.6f + 0.6f * energy01),
                        radius = NextRange(1.1f, 2.0f),
                        life = 0f,
                        maxLife = NextRange(0.24f, 0.45f),
                        isReady = isReady
                    };
                    break;
                }
            }
        }
    }

    private void SpawnBubble(int cell, float lx, float maxLy)
    {
        for (int i = 0; i < MaxBubbles; i++)
        {
            if (!_bubbles[i].active)
            {
                _bubbles[i] = new Bubble
                {
                    active = true,
                    cell = cell,
                    lx = Mathf.Clamp(lx + NextRange(-4f, 4f), 3f, CellPixelSize - 3f),
                    ly = Mathf.Clamp(NextRange(2f, Mathf.Max(3f, maxLy * 0.55f)), 2f, CellPixelSize - 2f),
                    radius = NextRange(0.95f, 1.85f),
                    speed = NextRange(16f, 34f),
                    phase = NextRange(0f, Mathf.PI * 2f)
                };
                return;
            }
        }
    }

    private void StepCellWavesAndTransitions(float dt)
    {
        const float tension = 310f;
        const float spread = 1450f;
        const float damping = 3.2f;

        for (int c = 0; c < CellCount; c++)
        {
            if (_completeFlash[c] > 0f) _completeFlash[c] = Mathf.Max(0f, _completeFlash[c] - dt * 2.8f);
            if (_consumeFlash[c] > 0f) _consumeFlash[c] = Mathf.Max(0f, _consumeFlash[c] - dt * 3.4f);
            if (_insufficientFlash[c] > 0f) _insufficientFlash[c] = Mathf.Max(0f, _insufficientFlash[c] - dt * 3.6f);

            if (_visualFill[c] >= 0.999f)
            {
                _purplePhase[c] = Mathf.Min(1f, _purplePhase[c] + dt * 3.8f);
            }
            else
            {
                _purplePhase[c] = Mathf.Max(0f, _purplePhase[c] - dt * 6f);
            }

            if (_visualFill[c] <= 0.005f)
            {
                for (int col = 0; col < WaveCols; col++)
                {
                    _waveH[c, col] = 0f;
                    _waveV[c, col] = 0f;
                }
                continue;
            }

            // Лёгкая фоновая живая рябь, когда ячейка частично заполнена
            if (_visualFill[c] < 0.999f)
            {
                float micro = Mathf.Sin(_time * 4.2f + c * 1.3f) * 0.25f;
                _waveV[c, WaveCols / 2] += micro * dt;
            }

            float maxWaveAmp = Mathf.Min(CellPixelSize * 0.24f, _visualFill[c] * CellPixelSize * 0.45f + 1.5f);
            float mean = 0f;

            for (int col = 0; col < WaveCols; col++)
            {
                float h = _waveH[c, col];
                float left = col > 0 ? _waveH[c, col - 1] : h;
                float right = col < WaveCols - 1 ? _waveH[c, col + 1] : h;
                float laplacian = left + right - 2f * h;

                float accel = -tension * h + spread * laplacian;
                float damp = _visualFill[c] >= 0.999f ? damping * 2.1f : damping;
                _waveV[c, col] = (_waveV[c, col] + accel * dt) * Mathf.Max(0f, 1f - damp * dt);
            }

            for (int col = 0; col < WaveCols; col++)
            {
                _waveH[c, col] = Mathf.Clamp(_waveH[c, col] + _waveV[c, col] * dt, -maxWaveAmp, maxWaveAmp);
                mean += _waveH[c, col];
            }

            // Строгое сохранение объёма
            mean /= WaveCols;
            for (int col = 0; col < WaveCols; col++)
            {
                _waveH[c, col] -= mean;
            }
        }
    }

    private void StepSplashDrops(float dt)
    {
        const float gravity = 360f;
        for (int i = 0; i < MaxSplashDrops; i++)
        {
            if (!_splashes[i].active) continue;
            ref SplashDrop s = ref _splashes[i];
            s.life += dt;
            if (s.life >= s.maxLife || s.cell < 0 || s.cell >= CellCount)
            {
                s.active = false;
                continue;
            }

            s.vy -= gravity * dt;
            s.lx += s.vx * dt;
            s.ly += s.vy * dt;

            if (s.lx < 1.5f) { s.lx = 1.5f; s.vx = Mathf.Abs(s.vx) * 0.55f; }
            else if (s.lx > CellPixelSize - 1.5f) { s.lx = CellPixelSize - 1.5f; s.vx = -Mathf.Abs(s.vx) * 0.55f; }

            if (s.ly > CellPixelSize - 1.5f) { s.ly = CellPixelSize - 1.5f; s.vy = -Mathf.Abs(s.vy) * 0.35f; }

            float surfaceLy = _visualFill[s.cell] * CellPixelSize;
            if (s.vy < 0f && s.ly <= surfaceLy + 0.5f)
            {
                ApplyImpactWave(s.cell, s.lx / Mathf.Max(1f, CellPixelSize), -0.65f, 1.2f);
                s.active = false;
            }
        }
    }

    private void StepBubbles(float dt)
    {
        for (int i = 0; i < MaxBubbles; i++)
        {
            if (!_bubbles[i].active) continue;
            ref Bubble b = ref _bubbles[i];
            if (b.cell < 0 || b.cell >= CellCount)
            {
                b.active = false;
                continue;
            }

            float surfaceLy = _visualFill[b.cell] * CellPixelSize;
            b.ly += b.speed * dt;
            b.lx = Mathf.Clamp(b.lx + Mathf.Sin(_time * 9f + b.phase) * 14f * dt, 2f, CellPixelSize - 2f);

            if (b.ly >= surfaceLy - 1.0f)
            {
                ApplyImpactWave(b.cell, b.lx / Mathf.Max(1f, CellPixelSize), 0.35f, 1.0f);
                b.active = false;
            }
        }
    }

    private void ReconcileIdleVolume(float dt)
    {
        bool anyDropActive = _pendingSpoutUnits > 0.01f;
        if (!anyDropActive)
        {
            for (int i = 0; i < MaxStreamDrops; i++)
            {
                if (_streamDrops[i].active)
                {
                    anyDropActive = true;
                    break;
                }
            }
        }

        if (anyDropActive)
        {
            _lastReconcileTimer = 0f;
            return;
        }

        _lastReconcileTimer += dt;
        if (_lastReconcileTimer < 0.04f) return;

        float targetRem = _logicalTargetUnits;
        for (int c = 0; c < CellCount; c++)
        {
            float targetFill = Mathf.Clamp01(targetRem / _unitsPerCell);
            targetRem = Mathf.Max(0f, targetRem - _unitsPerCell);

            float diff = targetFill - _visualFill[c];
            if (Mathf.Abs(diff) > 0.0005f)
            {
                _visualFill[c] = Mathf.MoveTowards(_visualFill[c], targetFill, dt * 3.5f);
                if (targetFill >= 0.999f && _visualFill[c] >= 0.999f)
                {
                    _completeFlash[c] = Mathf.Max(_completeFlash[c], 0.35f);
                }
            }
        }
    }

    private void BuildActiveDropBounds()
    {
        _activeDropCount = 0;
        for (int i = 0; i < MaxStreamDrops; i++)
        {
            if (!_streamDrops[i].active) continue;
            float rExtent = _streamDrops[i].radius * 2.5f + 1.5f;
            int slot = _activeDropCount;
            _activeDropIndices[slot] = i;
            _dropMinY[slot] = _streamDrops[i].y - rExtent;
            _dropMaxY[slot] = _streamDrops[i].y + rExtent;
            _dropMinX[slot] = _streamDrops[i].x - rExtent;
            _dropMaxX[slot] = _streamDrops[i].x + rExtent;
            _activeDropCount++;
        }
    }

    private int GetCellAtPixel(int px, int py, out int lx, out int ly)
    {
        lx = px - BorderPixelSize;
        ly = 0;
        if (lx < 0 || lx >= CellPixelSize) return -1;

        int innerY = py - BorderPixelSize;
        if (innerY < 0) return -1;

        int stride = CellPixelSize + DividerPixelSize;
        int cell = innerY / stride;
        if (cell >= CellCount) return -1;

        int local = innerY - cell * stride;
        if (local >= CellPixelSize) return -1; // горизонтальная перегородка

        ly = local;
        return cell;
    }

    private void RenderToPixels()
    {
        BuildActiveDropBounds();

        Color pourDeep = Color.Lerp(PouringColor, new Color(0.28f, 0.42f, 0f, 1f), 0.48f);
        Color pourBright = Color.Lerp(PouringColor, new Color(0.95f, 1f, 0.72f, 1f), 0.58f);
        Color readyDeep = Color.Lerp(ReadyCellColor, new Color(0.77f, 0.56f, 0.23f, 1f), 0.32f);
        Color readyBright = Color.Lerp(ReadyCellColor, Color.white, 0.54f);

        float radius = CellPixelSize * 0.5f;
        float stride = CellPixelSize + DividerPixelSize;
        for (int cell = 0; cell < CellCount; cell++)
            _readyPulse[cell] = 0.5f + 0.5f * Mathf.Sin(_time * 2.1f + cell * 1.73f);
        float aimPulse = _isAiming ? (0.5f + 0.5f * Mathf.Sin(_time * 16f)) : 0f;

        for (int py = 0; py < Height; py++)
        {
            int rowBase = py * Width;
            int nearestCell = Mathf.Clamp(Mathf.FloorToInt(
                (py + 0.5f - BorderPixelSize + DividerPixelSize * 0.5f) / stride), 0, CellCount - 1);
            float dyFromCenter = py + 0.5f - GetCellBottomY(nearestCell) - radius;
            float pulse = _readyPulse[nearestCell];
            float glowStrength = _visualFill[nearestCell] >= 0.999f
                ? _purplePhase[nearestCell] * Mathf.Lerp(0.20f, 0.43f, pulse) : 0f;
            Color glowColor = Color.Lerp(ReadyCellColor, readyBright, pulse * 0.4f);

            for (int px = 0; px < Width; px++)
            {
                int cell = GetCellAtPixel(px, py, out int lx, out int ly);
                float dxFromCenter = px + 0.5f - BorderPixelSize - radius;
                float distanceToEdge = radius - Mathf.Sqrt(dxFromCenter * dxFromCenter + dyFromCenter * dyFromCenter);
                float edgeCoverage = Mathf.Clamp01(distanceToEdge + 0.5f);
                if (cell < 0 || edgeCoverage <= 0f)
                {
                    float fade = Mathf.Clamp01(1f + distanceToEdge / Mathf.Lerp(3.5f, 5f, pulse));
                    glowColor.a = fade * fade * glowStrength;
                    _pixels[rowBase + px] = glowColor;
                    continue;
                }

                // Базовый тёмный стеклянный фон пустой камеры
                float glassStreak = (lx >= 3 && lx <= 4) ? 0.045f : ((lx == CellPixelSize - 3) ? 0.025f : 0f);
                Color col = EmptyChamberColor;
                col.r += glassStreak;
                col.g += glassStreak;
                col.b += glassStreak * 1.3f;

                // 1. Рендер жидкости внутри ячейки
                float fill = _visualFill[cell];
                if (fill > 0.002f)
                {
                    float uCol = (lx / (float)Mathf.Max(1, CellPixelSize - 1)) * (WaveCols - 1);
                    int c0 = Mathf.Clamp(Mathf.FloorToInt(uCol), 0, WaveCols - 1);
                    int c1 = Mathf.Clamp(c0 + 1, 0, WaveCols - 1);
                    float frac = uCol - c0;

                    float waveH = Mathf.Lerp(_waveH[cell, c0], _waveH[cell, c1], frac);
                    float slope = _waveH[cell, c1] - _waveH[cell, c0];

                    // Капиллярный мениск у боковых стеклянных стенок
                    float wallEdge = Mathf.Min(lx, CellPixelSize - 1 - lx);
                    float meniscus = Mathf.Exp(-wallEdge * 0.55f) * 1.45f * Mathf.Clamp01(fill * 8f);

                    float surfaceY = fill * CellPixelSize + waveH + meniscus;
                    float distBelowSurface = surfaceY - (ly + 0.35f);

                    if (distBelowSurface > -0.6f)
                    {
                        float coverage = Mathf.Clamp01((distBelowSurface + 0.6f) / 1.1f);
                        float phase = _purplePhase[cell];

                        // Глубина (Beer-Lambert): чем глубже от поверхности, тем гуще цвет
                        float depth01 = Mathf.Clamp01(distBelowSurface / Mathf.Max(8f, CellPixelSize * 0.85f));
                        Color baseDeep = Color.Lerp(pourDeep, readyDeep, phase);
                        Color baseCore = Color.Lerp(PouringColor, ReadyCellColor, phase);
                        Color baseHighlight = Color.Lerp(pourBright, readyBright, phase);

                        Color waterCol = Color.Lerp(baseCore, baseDeep, depth01 * 0.72f);

                        // Живые внутренние каустики и переливы воды
                        float causticA = Mathf.Sin(lx * 0.24f + _time * 3.4f + cell * 1.1f);
                        float causticB = Mathf.Cos(ly * 0.26f - _time * 2.8f + lx * 0.12f);
                        float caustic = Mathf.Clamp01(0.5f + 0.5f * (causticA * causticB));
                        float causticStrength = Mathf.Lerp(0.18f, 0.08f, phase);
                        waterCol = Color.Lerp(waterCol, baseHighlight, caustic * causticStrength);

                        if (fill >= 0.999f)
                        {
                            Color warmYellow = Color.Lerp(ReadyCellColor, readyDeep, 0.35f);
                            Color tint = Color.Lerp(warmYellow, readyBright, pulse);
                            waterCol = Color.Lerp(waterCol, tint, phase * (0.14f + 0.08f * caustic));
                        }

                        // Волна алхимического перехода цвета #C9FF00 -> #FFE478
                        if (_completeFlash[cell] > 0.01f)
                        {
                            waterCol = Color.Lerp(waterCol, Color.white, _completeFlash[cell] * 0.55f);
                        }

                        // Френелевский мокрый блик на мениске поверхности
                        if (distBelowSurface < 2.2f)
                        {
                            float foam = Mathf.Clamp01(1f - Mathf.Max(0f, distBelowSurface) / 2.2f);
                            float angleSpec = Mathf.Clamp01(0.55f + Mathf.Abs(slope) * 0.45f);
                            waterCol = Color.Lerp(waterCol, baseHighlight, foam * 0.72f * angleSpec);
                            if (distBelowSurface < 0.9f)
                            {
                                waterCol = Color.Lerp(waterCol, Color.white, 0.35f * angleSpec);
                            }
                        }

                        // Стеклянный боковой блик поверх воды
                        waterCol.r += glassStreak * 0.7f;
                        waterCol.g += glassStreak * 0.7f;
                        waterCol.b += glassStreak * 0.9f;
                        waterCol.a = 1f;

                        col = Color.Lerp(col, waterCol, coverage);
                    }
                }

                // 2. Всплывающие пузырьки внутри жидкости
                for (int b = 0; b < MaxBubbles; b++)
                {
                    if (!_bubbles[b].active || _bubbles[b].cell != cell) continue;
                    float dx = lx - _bubbles[b].lx;
                    float dy = ly - _bubbles[b].ly;
                    float distSq = dx * dx + dy * dy;
                    float r = _bubbles[b].radius;
                    if (distSq <= r * r * 1.3f)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        float rim = Mathf.Clamp01(1f - Mathf.Abs(dist - r * 0.7f) / Mathf.Max(0.5f, r * 0.45f));
                        col = Color.Lerp(col, Color.white, rim * 0.55f);
                    }
                }

                // 3. Падающие метаболы струи (видны сквозь пустые камеры и над поверхностью воды!)
                if (_activeDropCount > 0 && (fill < 0.999f || ly > fill * CellPixelSize - 1f))
                {
                    float field = 0f;
                    float gradX = 0f;
                    float gradY = 0f;

                    for (int k = 0; k < _activeDropCount; k++)
                    {
                        if (py < _dropMinY[k] || py > _dropMaxY[k] || px < _dropMinX[k] || px > _dropMaxX[k]) continue;

                        ref readonly StreamDrop d = ref _streamDrops[_activeDropIndices[k]];
                        float dx = px - d.x;
                        float dy = py - d.y;
                        float distSq = dx * dx + dy * dy + 0.35f;
                        float rSq = d.radius * d.radius;
                        float contrib = rSq / distSq;
                        field += contrib;

                        float inv = -2f * contrib / distSq;
                        gradX += dx * inv;
                        gradY += dy * inv;
                    }

                    if (field >= 0.72f)
                    {
                        float alpha = Mathf.Clamp01((field - 0.72f) / 0.45f);
                        float gradLen = Mathf.Sqrt(gradX * gradX + gradY * gradY) + 0.0001f;
                        // Свет падает сверху-слева (-0.55, 0.83)
                        float ndl = Mathf.Clamp01((gradX * -0.55f + gradY * 0.83f) / gradLen * 0.5f + 0.5f);
                        Color dropCol = Color.Lerp(pourDeep, PouringColor, Mathf.Clamp01((field - 0.72f) * 0.9f));
                        dropCol = Color.Lerp(dropCol, pourBright, ndl * 0.55f);
                        if (field > 1.35f && ndl > 0.72f)
                        {
                            dropCol = Color.Lerp(dropCol, Color.white, (ndl - 0.72f) * 1.8f);
                        }
                        dropCol.a = 1f;
                        col = Color.Lerp(col, dropCol, alpha);
                    }
                }

                // 4. Брызги (Crown Splash)
                for (int s = 0; s < MaxSplashDrops; s++)
                {
                    if (!_splashes[s].active || _splashes[s].cell != cell) continue;
                    float dx = lx - _splashes[s].lx;
                    float dy = ly - _splashes[s].ly;
                    float r = _splashes[s].radius;
                    float distSq = dx * dx + dy * dy;
                    if (distSq <= r * r)
                    {
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(distSq) / Mathf.Max(0.5f, r));
                        Color sc = _splashes[s].isReady ? readyBright : pourBright;
                        col = Color.Lerp(col, sc, a * 0.92f);
                    }
                }

                // 5. Индикаторы состояния ячейки (резерв прицеливания, трата, нехватка ячеек)
                bool isBorderPixel = distanceToEdge <= 2f;
                col = Color.Lerp(FrameColor, col, Mathf.Clamp01(distanceToEdge - 1.5f));

                if (_isAiming && cell == _aimCellIndex)
                {
                    if (isBorderPixel)
                    {
                        col = Color.Lerp(col, Color.Lerp(new Color(1f, 0.35f, 0.35f, 1f), Color.white, _aimRemaining01), 0.35f + 0.5f * aimPulse);
                    }
                }

                if (_consumeFlash[cell] > 0.01f)
                {
                    col = Color.Lerp(col, readyBright, _consumeFlash[cell] * 0.65f);
                }

                if (_insufficientFlash[cell] > 0.01f)
                {
                    Color warn = new Color(1f, 0.22f, 0.32f, 1f);
                    col = Color.Lerp(col, warn, _insufficientFlash[cell] * (isBorderPixel ? 0.95f : 0.42f));
                }

                col.a *= edgeCoverage;
                _pixels[rowBase + px] = col;
            }
        }
    }

    private int GetCellBottomY(int cell)
    {
        return BorderPixelSize + cell * (CellPixelSize + DividerPixelSize);
    }

    private float Next01()
    {
        uint x = _rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rngState = x;
        return (x & 0x00FFFFFFu) / 16777216f;
    }

    private float NextRange(float min, float max)
    {
        return Mathf.Lerp(min, max, Next01());
    }
}
