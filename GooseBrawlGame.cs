using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Точка входа: создает весь прототип сам при загрузке первой сцены.
public static class GooseBrawlBootstrap
{
    private static bool _started;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartGame()
    {
        if (_started) return;
        _started = true;
        new GameObject("GooseBrawlGame").AddComponent<GooseBrawlGame>();
    }
}

public class GooseBrawlGame : MonoBehaviour
{
    // ---------- Настройки ----------
    private const float HalfX = 20f;
    private const float HalfZ = 14f;
    private const float PlayerSpeed = 6.5f;
    private const float EnemySpeed = 4f;
    private const float GooseRadius = 0.6f;
    private const float MaxHealth = 100f;
    private const int MaxCharges = 3;
    private const float RechargeTime = 1.6f;
    private const float FireInterval = 0.28f;
    private const float RespawnTime = 3f;
    private const float SuperMax = 100f;
    private const float SuperPerHit = 14f;
    private const float SuperDamage = 45f;
    private const float SuperRadius = 3.5f;
    private const float DashTime = 0.35f;
    private const float DashSpeed = 18f;
    private const int CrystalsToWin = 10;
    private const float HoldToWin = 15f;
    private const float CrystalSpawnInterval = 6f;
    private const int MaxCrystals = 3;
    private const float CrystalPickupRadius = 1.2f;

    private enum GameState { Playing, Won, Lost }

    private struct Box
    {
        public Vector2 C;
        public Vector2 H;
        public Box(Vector2 c, Vector2 h) { C = c; H = h; }
    }

    private class Goose
    {
        public bool IsPlayer;
        public Transform Root;
        public Transform LeftWing;
        public Transform RightWing;
        public Transform HealthBar;
        public Transform HealthFill;
        public float Health = MaxHealth;
        public bool Alive = true;
        public float RespawnTimer;
        public int Charges = MaxCharges;
        public float RechargeTimer;
        public float FireCooldown;
        public float Super;
        public int Crystals;
        public Vector3 Facing = Vector3.forward;
        public float DashTimer;
        public Vector3 DashDir = Vector3.forward;
        public Vector2 Waypoint;
        public float WaypointTimer;
        public float AiShootTimer;
    }

    private class Projectile
    {
        public Goose Owner;
        public Transform T;
        public Vector2 Pos;
        public Vector2 Dir;
        public float Speed;
        public float Life;
        public float Damage;
        public float Radius;
    }

    private class Crystal
    {
        public Transform T;
        public Vector3 BasePos;
        public float Phase;
    }

    private class Effect
    {
        public Transform T;
        public float Life;
        public float Duration;
        public Vector3 FinalScale;
    }

    // Препятствия: центр x, z и половины размеров x, z
    private static readonly Vector4[] CoverSpots =
    {
        new Vector4(-9f, 5f, 1.5f, 1.5f),
        new Vector4(9f, -5f, 1.5f, 1.5f),
        new Vector4(-14f, -6f, 2f, 1f),
        new Vector4(14f, 6f, 2f, 1f),
        new Vector4(0f, 8f, 3f, 0.8f),
        new Vector4(0f, -8f, 3f, 0.8f)
    };

    private static readonly Vector2[] PlayerSpawns =
    {
        new Vector2(-15f, 0f), new Vector2(-15f, -9f), new Vector2(-15f, 9f)
    };

    private static readonly Vector2[] EnemySpawns =
    {
        new Vector2(15f, -9f), new Vector2(15f, 9f), new Vector2(12f, 0f)
    };

    // ---------- Состояние ----------
    private readonly List<Goose> _geese = new List<Goose>();
    private readonly List<Box> _boxes = new List<Box>();
    private readonly List<Projectile> _projectiles = new List<Projectile>();
    private readonly List<Crystal> _crystals = new List<Crystal>();
    private readonly List<Effect> _effects = new List<Effect>();

    private Camera _cam;
    private Vector3 _camVelocity;
    private Transform _world;
    private Goose _player;
    private GameState _state = GameState.Playing;
    private float _crystalTimer;
    private int _playerScore;
    private int _enemyScore;
    private float _playerHold;
    private float _enemyHold;
    private bool _superRequested;

    private VirtualJoystick _moveStick;
    private VirtualJoystick _aimStick;
    private Text _scoreText;
    private Text _holdText;
    private Text _statusText;
    private Text _superLabel;
    private Text _resultText;
    private Image _hpFill;
    private Image _superFill;
    private Image _superButtonImage;
    private readonly Image[] _pips = new Image[MaxCharges];
    private GameObject _resultPanel;

    // ---------- Запуск ----------
    private void Start()
    {
        SetupCameraAndLight();
        SetupEventSystem();
        BuildHud();
        BuildWorld();
    }

    private void SetupCameraAndLight()
    {
        foreach (var c in FindObjectsOfType<Camera>()) Destroy(c.gameObject);
        foreach (var l in FindObjectsOfType<Light>()) Destroy(l.gameObject);

        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        _cam = camGo.GetComponent<Camera>();
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.55f, 0.8f, 0.95f);
        _cam.fieldOfView = 50f;
        _cam.nearClipPlane = 0.3f;
        _cam.farClipPlane = 200f;
        camGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
        camGo.transform.position = new Vector3(-15f, 16f, -22f);

        var sun = new GameObject("Sun", typeof(Light));
        var light = sun.GetComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
    }

    private void SetupEventSystem()
    {
        if (FindObjectOfType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    // ---------- Интерфейс ----------
    private void BuildHud()
    {
        var canvasGo = new GameObject("HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        Transform hud = canvasGo.transform;

        _scoreText = MakeText(hud, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(900f, 70f), 44, TextAnchor.MiddleCenter);
        _holdText = MakeText(hud, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(900f, 60f), 36, TextAnchor.MiddleCenter);
        _statusText = MakeText(hud, new Vector2(0.5f, 0.5f), new Vector2(0f, 300f), new Vector2(900f, 80f), 40, TextAnchor.MiddleCenter);

        // Здоровье игрока (верхний левый угол)
        MakeImage(hud, new Vector2(0f, 1f), new Vector2(30f, -40f), new Vector2(420f, 36f), new Color(0f, 0f, 0f, 0.5f));
        _hpFill = MakeImage(hud, new Vector2(0f, 1f), new Vector2(30f, -40f), new Vector2(420f, 36f), new Color(0.4f, 0.95f, 0.4f));
        _hpFill.type = Image.Type.Filled;
        _hpFill.fillMethod = Image.FillMethod.Horizontal;

        // Шкала Супера
        MakeImage(hud, new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(600f, 30f), new Color(0f, 0f, 0f, 0.5f));
        _superFill = MakeImage(hud, new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(600f, 30f), new Color(1f, 0.8f, 0.2f));
        _superFill.type = Image.Type.Filled;
        _superFill.fillMethod = Image.FillMethod.Horizontal;

        // Три слота атаки
        for (int i = 0; i < MaxCharges; i++)
            _pips[i] = MakeImage(hud, new Vector2(1f, 0f), new Vector2(-300f + i * 80f, 430f), new Vector2(50f, 50f), Color.white);

        // Джойстики
        _moveStick = MakeJoystick(hud, new Vector2(0f, 0f), new Vector2(230f, 260f), 120f);
        _aimStick = MakeJoystick(hud, new Vector2(1f, 0f), new Vector2(-230f, 260f), 120f);

        // Кнопка Супера
        _superButtonImage = MakeImage(hud, new Vector2(1f, 0f), new Vector2(-230f, 580f), new Vector2(200f, 200f), new Color(0.5f, 0.5f, 0.5f, 0.6f));
        var superBtn = _superButtonImage.gameObject.AddComponent<Button>();
        superBtn.targetGraphic = _superButtonImage;
        superBtn.onClick.AddListener(() => { _superRequested = true; });
        _superLabel = MakeText(_superButtonImage.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200f, 200f), 40, TextAnchor.MiddleCenter);
        _superLabel.text = "СУПЕР";

        // Панель результата
        var panelImg = MakeImage(hud, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.7f));
        var panelRt = (RectTransform)panelImg.transform;
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;
        _resultPanel = panelImg.gameObject;

        _resultText = MakeText(panelImg.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(900f, 200f), 96, TextAnchor.MiddleCenter);

        var restartImg = MakeImage(panelImg.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -100f), new Vector2(380f, 130f), new Color(0.2f, 0.7f, 1f));
        var restartBtn = restartImg.gameObject.AddComponent<Button>();
        restartBtn.targetGraphic = restartImg;
        restartBtn.onClick.AddListener(BuildWorld);
        MakeText(restartImg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(380f, 130f), 48, TextAnchor.MiddleCenter).text = "Заново";

        _resultPanel.SetActive(false);
    }

    private VirtualJoystick MakeJoystick(Transform parent, Vector2 anchor, Vector2 pos, float radius)
    {
        var baseImg = MakeImage(parent, anchor, pos, new Vector2(radius * 2f, radius * 2f), new Color(1f, 1f, 1f, 0.18f));
        var js = baseImg.gameObject.AddComponent<VirtualJoystick>();
        var knob = MakeImage(baseImg.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(radius, radius), new Color(1f, 1f, 1f, 0.5f));
        knob.raycastTarget = false;
        js.Init(knob.rectTransform, radius);
        return js;
    }

    private static void Place(Transform t, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        t.SetParent(parent, false);
        var rt = (RectTransform)t;
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static Image MakeImage(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject("Image", typeof(RectTransform), typeof(Image));
        Place(go.transform, parent, anchor, pos, size);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private static Text MakeText(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
        Place(go.transform, parent, anchor, pos, size);
        var t = go.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        go.GetComponent<Outline>().effectDistance = new Vector2(2f, -2f);
        return t;
    }

    private void UpdateHud()
    {
        _scoreText.text = $"Игрок {_playerScore}  :  {_enemyScore} Враги";

        if (_state != GameState.Playing)
        {
            _holdText.text = "";
            _statusText.text = "";
        }
        else
        {
            if (_player.Alive)
            {
                _holdText.text = _player.Crystals >= CrystalsToWin
                    ? $"Держи! Осталось {Mathf.Max(0f, HoldToWin - _playerHold):0.0} c"
                    : $"Кристаллы: {_player.Crystals}/{CrystalsToWin}";
                _statusText.text = _enemyHold > 0f ? "Враги держат кристаллы!" : "";
            }
            else
            {
                _holdText.text = "";
                _statusText.text = $"Возрождение через {Mathf.Ceil(_player.RespawnTimer)} c";
            }
        }

        _hpFill.fillAmount = Mathf.Clamp01(_player.Health / MaxHealth);
        _superFill.fillAmount = _player.Super / SuperMax;
        _superButtonImage.color = _player.Super >= SuperMax
            ? new Color(1f, 0.75f, 0.1f, 1f)
            : new Color(0.5f, 0.5f, 0.5f, 0.6f);

        for (int i = 0; i < MaxCharges; i++)
            _pips[i].color = i < _player.Charges ? Color.white : new Color(1f, 1f, 1f, 0.25f);
    }

    // ---------- Мир ----------
    private void BuildWorld()
    {
        if (_world != null) Destroy(_world.gameObject);
        _world = new GameObject("World").transform;

        _geese.Clear();
        _boxes.Clear();
        _projectiles.Clear();
        _crystals.Clear();
        _effects.Clear();
        _playerScore = 0;
        _enemyScore = 0;
        _playerHold = 0f;
        _enemyHold = 0f;
        _crystalTimer = 0f;
        _superRequested = false;
        _state = GameState.Playing;

        BuildArena();
        _player = SpawnGoose(true, PlayerSpawns[0]);
        for (int i = 0; i < EnemySpawns.Length; i++) SpawnGoose(false, EnemySpawns[i]);
        for (int i = 0; i < 2; i++) SpawnCrystal();

        _resultPanel.SetActive(false);
    }

    private void BuildArena()
    {
        // Пол
        Prim(PrimitiveType.Cube, _world, new Vector3(0f, -0.25f, 0f), new Vector3(HalfX * 2f, 0.5f, HalfZ * 2f), new Color(0.5f, 0.8f, 0.45f));
        // Зона захвата кристаллов в центре
        Prim(PrimitiveType.Cylinder, _world, new Vector3(0f, 0.02f, 0f), new Vector3(8f, 0.01f, 8f), new Color(0.95f, 0.9f, 0.6f));

        // Стены по периметру
        AddBox(new Vector2(0f, HalfZ + 0.5f), new Vector2(HalfX + 1f, 0.5f), true);
        AddBox(new Vector2(0f, -HalfZ - 0.5f), new Vector2(HalfX + 1f, 0.5f), true);
        AddBox(new Vector2(-HalfX - 0.5f, 0f), new Vector2(0.5f, HalfZ + 1f), true);
        AddBox(new Vector2(HalfX + 0.5f, 0f), new Vector2(0.5f, HalfZ + 1f), true);

        // Укрытия
        foreach (Vector4 c in CoverSpots)
            AddBox(new Vector2(c.x, c.y), new Vector2(c.z, c.w), false);
    }

    private void AddBox(Vector2 c, Vector2 h, bool wall)
    {
        _boxes.Add(new Box(c, h));
        float height = wall ? 2.5f : 1.6f;
        Color col = wall ? new Color(0.72f, 0.55f, 0.4f) : new Color(0.35f, 0.62f, 0.3f);
        Prim(PrimitiveType.Cube, _world, new Vector3(c.x, height * 0.5f, c.y), new Vector3(h.x * 2f, height, h.y * 2f), col);
    }

    private static Transform Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        var t = go.transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        t.localScale = scale;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.GetComponent<Renderer>().material = MakeMat(color);
        return t;
    }

    private static Material MakeMat(Color color)
    {
        Shader shader = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
        var m = new Material(shader);
        m.color = color;
        return m;
    }

    private static Vector2 Flat(Vector3 v)
    {
        return new Vector2(v.x, v.z);
    }

    // ---------- Гуси из примитивов ----------
    private Goose SpawnGoose(bool isPlayer, Vector2 pos)
    {
        var g = new Goose { IsPlayer = isPlayer };
        var rootGo = new GameObject(isPlayer ? "PlayerGoose" : "EnemyGoose");
        rootGo.transform.SetParent(_world, false);
        g.Root = rootGo.transform;
        g.Root.position = new Vector3(pos.x, 0f, pos.y);
        Transform r = g.Root;

        Color body = isPlayer ? Color.white : new Color(0.8f, 0.82f, 0.88f);
        Color wing = isPlayer ? new Color(0.92f, 0.92f, 0.95f) : new Color(0.68f, 0.7f, 0.78f);
        Color beak = isPlayer ? new Color(1f, 0.5f, 0.1f) : new Color(0.9f, 0.25f, 0.2f);

        Prim(PrimitiveType.Sphere, r, new Vector3(0f, 0.75f, 0f), new Vector3(1.1f, 0.95f, 1.4f), body);
        Prim(PrimitiveType.Sphere, r, new Vector3(0f, 1.6f, 0.55f), new Vector3(0.8f, 0.8f, 0.8f), body);
        Prim(PrimitiveType.Cube, r, new Vector3(0f, 1.55f, 1.05f), new Vector3(0.35f, 0.14f, 0.42f), beak);
        Prim(PrimitiveType.Sphere, r, new Vector3(-0.18f, 1.75f, 0.85f), new Vector3(0.12f, 0.12f, 0.12f), Color.black);
        Prim(PrimitiveType.Sphere, r, new Vector3(0.18f, 1.75f, 0.85f), new Vector3(0.12f, 0.12f, 0.12f), Color.black);
        Prim(PrimitiveType.Cube, r, new Vector3(-0.28f, 0.18f, 0.1f), new Vector3(0.16f, 0.36f, 0.3f), beak);
        Prim(PrimitiveType.Cube, r, new Vector3(0.28f, 0.18f, 0.1f), new Vector3(0.16f, 0.36f, 0.3f), beak);

        g.LeftWing = MakeWing(r, -1f, wing);
        g.RightWing = MakeWing(r, 1f, wing);

        if (!isPlayer) MakeHealthBar(g);

        _geese.Add(g);
        return g;
    }

    private static Transform MakeWing(Transform root, float side, Color color)
    {
        var pivot = new GameObject(side < 0f ? "LeftWing" : "RightWing").transform;
        pivot.SetParent(root, false);
        pivot.localPosition = new Vector3(side * 0.5f, 0.95f, 0f);
        Prim(PrimitiveType.Cube, pivot, new Vector3(side * 0.35f, 0f, 0f), new Vector3(0.7f, 0.12f, 0.9f), color);
        return pivot;
    }

    private static void MakeHealthBar(Goose g)
    {
        var bar = new GameObject("HealthBar").transform;
        bar.SetParent(g.Root, false);
        Prim(PrimitiveType.Quad, bar, Vector3.zero, new Vector3(1.6f, 0.22f, 1f), new Color(0.1f, 0.1f, 0.1f));
        g.HealthBar = bar;
        g.HealthFill = Prim(PrimitiveType.Quad, bar, new Vector3(0f, 0f, -0.01f), new Vector3(1.6f, 0.18f, 1f), new Color(0.35f, 0.95f, 0.35f));
    }

    private void UpdateBars()
    {
        Vector3 camPos = _cam.transform.position;
        foreach (var g in _geese)
        {
            if (g.IsPlayer || !g.Alive || g.HealthBar == null) continue;
            g.HealthBar.position = g.Root.position + Vector3.up * 2.2f;
            g.HealthBar.rotation = Quaternion.LookRotation(g.HealthBar.position - camPos);
            float f = Mathf.Clamp01(g.Health / MaxHealth);
            g.HealthFill.localScale = new Vector3(1.6f * f, 0.18f, 1f);
            g.HealthFill.localPosition = new Vector3(-0.8f * (1f - f), 0f, -0.01f);
        }
    }

    private void UpdateGooseVisuals(float dt)
    {
        foreach (var g in _geese)
        {
            if (!g.Alive) continue;
            if (g.Facing.sqrMagnitude > 0.01f)
                g.Root.rotation = Quaternion.Slerp(g.Root.rotation, Quaternion.LookRotation(g.Facing), 12f * dt);

            // Крылья: в покое легкое покачивание, при Супере распушены
            float spread = g.DashTimer > 0f ? 70f : -10f + Mathf.Sin(Time.time * 8f) * 4f;
            g.LeftWing.localRotation = Quaternion.Euler(0f, 0f, -spread);
            g.RightWing.localRotation = Quaternion.Euler(0f, 0f, spread);
        }
    }

    private void UpdateCamera()
    {
        Vector3 target = _player.Root.position + new Vector3(0f, 16f, -12f);
        _cam.transform.position = Vector3.SmoothDamp(_cam.transform.position, target, ref _camVelocity, 0.3f);
    }

    // ---------- Коллизии ----------
    private Vector2 ResolveCircle(Vector2 p, float r)
    {
        for (int iter = 0; iter < 2; iter++)
        {
            foreach (var b in _boxes)
            {
                Vector2 d = p - b.C;
                Vector2 closest = new Vector2(Mathf.Clamp(d.x, -b.H.x, b.H.x), Mathf.Clamp(d.y, -b.H.y, b.H.y));
                Vector2 diff = d - closest;
                float dist = diff.magnitude;
                if (dist >= r) continue;

                if (dist > 0.00001f)
                {
                    p += diff / dist * (r - dist);
                }
                else
                {
                    // Центр внутри препятствия: выталкиваем по ближайшей стороне
                    float penX = b.H.x - Mathf.Abs(d.x);
                    float penY = b.H.y - Mathf.Abs(d.y);
                    if (penX < penY) p.x = b.C.x + Mathf.Sign(d.x) * (b.H.x + r);
                    else p.y = b.C.y + Mathf.Sign(d.y) * (b.H.y + r);
                }
            }
        }
        return p;
    }

    private bool InsideAnyBox(Vector2 p)
    {
        foreach (var b in _boxes)
        {
            if (Mathf.Abs(p.x - b.C.x) < b.H.x && Mathf.Abs(p.y - b.C.y) < b.H.y) return true;
        }
        return false;
    }

    private void MoveGoose(Goose g, Vector3 delta)
    {
        Vector2 p = Flat(g.Root.position) + new Vector2(delta.x, delta.z);
        p = ResolveCircle(p, GooseRadius);
        g.Root.position = new Vector3(p.x, 0f, p.y);
    }

    // ---------- Бой ----------
    private void Fire(Goose g, Vector2 dir)
    {
        if (!g.Alive || g.Charges <= 0) return;
        g.Charges--;
        g.FireCooldown = FireInterval;

        if (g.IsPlayer)
        {
            // Три пера веером
            for (int i = -1; i <= 1; i++)
                SpawnProjectile(g, Rotate(dir, i * 12f), false);
        }
        else
        {
            // Враги: перо или звуковая волна
            bool wave = Random.value < 0.35f;
            SpawnProjectile(g, dir, wave);
        }
    }

    private static Vector2 Rotate(Vector2 v, float deg)
    {
        float r = deg * Mathf.Deg2Rad;
        return new Vector2(v.x * Mathf.Cos(r) - v.y * Mathf.Sin(r), v.x * Mathf.Sin(r) + v.y * Mathf.Cos(r));
    }

    private void SpawnProjectile(Goose owner, Vector2 dir, bool wave)
    {
        var p = new Projectile
        {
            Owner = owner,
            Dir = dir.normalized,
            Speed = wave ? 10f : 16f,
            Life = wave ? 0.9f : 1.1f,
            Damage = wave ? 10f : 9f,
            Radius = wave ? 0.9f : 0.35f
        };
        p.Pos = Flat(owner.Root.position) + p.Dir * 0.9f;
        p.T = wave
            ? Prim(PrimitiveType.Sphere, _world, Vector3.zero, new Vector3(1.4f, 0.2f, 1.4f), new Color(1f, 0.6f, 0.2f))
            : Prim(PrimitiveType.Cube, _world, Vector3.zero, new Vector3(0.14f, 0.05f, 0.45f), Color.white);
        p.T.rotation = Quaternion.LookRotation(new Vector3(p.Dir.x, 0f, p.Dir.y));
        _projectiles.Add(p);
    }

    private void UpdateProjectiles(float dt)
    {
        for (int i = _projectiles.Count - 1; i >= 0; i--)
        {
            var p = _projectiles[i];
            p.Life -= dt;
            p.Pos += p.Dir * p.Speed * dt;

            bool remove = p.Life <= 0f || InsideAnyBox(p.Pos);

            if (!remove)
            {
                foreach (var g in _geese)
                {
                    if (g == p.Owner || !g.Alive) continue;
                    if (Vector2.Distance(p.Pos, Flat(g.Root.position)) < p.Radius + GooseRadius)
                    {
                        Damage(g, p.Damage, p.Owner);
                        remove = true;
                        break;
                    }
                }
            }

            if (remove)
            {
                Destroy(p.T.gameObject);
                _projectiles.RemoveAt(i);
            }
            else
            {
                p.T.position = new Vector3(p.Pos.x, 1.2f, p.Pos.y);
            }
        }
    }

    private void Damage(Goose target, float amount, Goose attacker)
    {
        if (!target.Alive) return;
        target.Health -= amount;
        if (attacker != null && attacker.IsPlayer && _state == GameState.Playing)
            attacker.Super = Mathf.Min(SuperMax, attacker.Super + SuperPerHit);
        if (target.Health <= 0f) Kill(target);
    }

    private void Kill(Goose g)
    {
        g.Alive = false;
        g.Health = 0f;
        g.Crystals = 0;
        g.DashTimer = 0f;
        g.RespawnTimer = RespawnTime;
        g.Root.gameObject.SetActive(false);
    }

    private void UpdateRespawns(float dt)
    {
        foreach (var g in _geese)
        {
            if (g.Alive) continue;
            if (g.IsPlayer && _state != GameState.Playing) continue;
            g.RespawnTimer -= dt;
            if (g.RespawnTimer <= 0f) Respawn(g);
        }
    }

    private void Respawn(Goose g)
    {
        Vector2 p = g.IsPlayer
            ? PlayerSpawns[Random.Range(0, PlayerSpawns.Length)]
            : EnemySpawns[Random.Range(0, EnemySpawns.Length)];
        g.Root.position = new Vector3(p.x, 0f, p.y);
        g.Root.gameObject.SetActive(true);
        g.Alive = true;
        g.Health = MaxHealth;
        g.Charges = MaxCharges;
        g.RechargeTimer = 0f;
        g.DashTimer = 0f;
    }

    private void UpdateRecharge(float dt)
    {
        foreach (var g in _geese)
        {
            if (!g.Alive) continue;
            g.FireCooldown -= dt;
            if (g.Charges < MaxCharges)
            {
                if (g.RechargeTimer <= 0f) g.RechargeTimer = RechargeTime;
                g.RechargeTimer -= dt;
                if (g.RechargeTimer <= 0f)
                {
                    g.Charges++;
                    g.RechargeTimer = 0f;
                }
            }
        }
    }

    private Goose NearestEnemy(Vector2 from, float maxDist)
    {
        Goose best = null;
        float bestD = maxDist;
        foreach (var g in _geese)
        {
            if (g.IsPlayer || !g.Alive) continue;
            float d = Vector2.Distance(from, Flat(g.Root.position));
            if (d < bestD)
            {
                bestD = d;
                best = g;
            }
        }
        return best;
    }

    // ---------- Супер ----------
    private void TryStartSuper(Goose p)
    {
        if (p.Super < SuperMax || p.DashTimer > 0f) return;
        p.DashTimer = DashTime;
        p.DashDir = p.Facing.sqrMagnitude > 0.01f ? p.Facing.normalized : Vector3.forward;
        p.Super = 0f;
    }

    private void SuperImpact(Goose p)
    {
        Vector2 center = Flat(p.Root.position);
        SpawnRing(center);
        foreach (var g in _geese)
        {
            if (g == p || !g.Alive) continue;
            if (Vector2.Distance(center, Flat(g.Root.position)) <= SuperRadius)
                Damage(g, SuperDamage, p);
        }
    }

    private void SpawnRing(Vector2 pos)
    {
        var t = Prim(PrimitiveType.Cylinder, _world, new Vector3(pos.x, 0.05f, pos.y),
            new Vector3(0.1f, 0.02f, 0.1f), new Color(1f, 0.7f, 0.2f));
        _effects.Add(new Effect
        {
            T = t,
            Life = 0.4f,
            Duration = 0.4f,
            FinalScale = new Vector3(SuperRadius * 2f, 0.02f, SuperRadius * 2f)
        });
    }

    private void UpdateEffects(float dt)
    {
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var e = _effects[i];
            e.Life -= dt;
            if (e.Life <= 0f)
            {
                Destroy(e.T.gameObject);
                _effects.RemoveAt(i);
                continue;
            }
            float k = 1f - e.Life / e.Duration;
            e.T.localScale = Vector3.Lerp(new Vector3(0.1f, 0.02f, 0.1f), e.FinalScale, k);
        }
    }

    // ---------- Управление игроком ----------
    private void UpdatePlayer(float dt)
    {
        Goose p = _player;
        if (!p.Alive) return;

        if (_superRequested)
        {
            _superRequested = false;
            TryStartSuper(p);
        }

        if (p.DashTimer > 0f)
        {
            p.DashTimer -= dt;
            MoveGoose(p, p.DashDir * DashSpeed * dt);
            if (p.DashTimer <= 0f) SuperImpact(p);
            return;
        }

        Vector2 move = _moveStick.Value;
        MoveGoose(p, new Vector3(move.x, 0f, move.y) * PlayerSpeed * dt);
        if (move.sqrMagnitude > 0.01f)
            p.Facing = new Vector3(move.x, 0f, move.y).normalized;

        Vector2 aim = _aimStick.Value;
        if (aim.magnitude > 0.1f)
            p.Facing = new Vector3(aim.x, 0f, aim.y).normalized;
        if (aim.magnitude > 0.25f && p.FireCooldown <= 0f)
            Fire(p, aim.normalized);

        // Короткое нажатие на правый стик: автоатака по ближайшему врагу
        if (_aimStick.TapPending)
        {
            _aimStick.TapPending = false;
            Vector2 from = Flat(p.Root.position);
            Goose target = NearestEnemy(from, 12f);
            Vector2 dir = target != null
                ? (Flat(target.Root.position) - from).normalized
                : Flat(p.Facing);
            Fire(p, dir);
        }
    }

    // ---------- Враги ----------
    private void UpdateEnemies(float dt)
    {
        Goose player = _player;
        foreach (var e in _geese)
        {
            if (e.IsPlayer || !e.Alive) continue;
            e.AiShootTimer -= dt;

            Vector2 pos = Flat(e.Root.position);
            Vector2 pPos = Flat(player.Root.position);
            float playerDist = player.Alive ? Vector2.Distance(pos, pPos) : float.MaxValue;
            Vector2 target;

            if (playerDist < 11f)
            {
                // Преследование и стрельба
                target = playerDist > 6f ? pPos : pos;
                Vector2 toPlayer = (pPos - pos).normalized;
                e.Facing = new Vector3(toPlayer.x, 0f, toPlayer.y);
                if (playerDist < 9.5f && e.AiShootTimer <= 0f && e.Charges > 0)
                {
                    Fire(e, toPlayer);
                    e.AiShootTimer = Random.Range(0.7f, 1.4f);
                }
            }
            else
            {
                // Кристаллы рядом, иначе патруль
                Crystal c = NearestCrystal(pos, 16f);
                if (c != null)
                {
                    target = Flat(c.T.position);
                }
                else
                {
                    if (e.WaypointTimer <= 0f || Vector2.Distance(pos, e.Waypoint) < 1f)
                    {
                        e.Waypoint = RandomPoint();
                        e.WaypointTimer = Random.Range(3f, 6f);
                    }
                    e.WaypointTimer -= dt;
                    target = e.Waypoint;
                }
            }

            Vector2 delta = target - pos;
            if (delta.magnitude > 0.2f)
            {
                Vector2 step = delta.normalized * EnemySpeed * dt;
                MoveGoose(e, new Vector3(step.x, 0f, step.y));
                if (playerDist >= 11f)
                    e.Facing = new Vector3(delta.x, 0f, delta.y).normalized;
            }
        }
    }

    private Vector2 RandomPoint()
    {
        return new Vector2(Random.Range(-HalfX + 3f, HalfX - 3f), Random.Range(-HalfZ + 3f, HalfZ - 3f));
    }

    // ---------- Режим «Захват кристаллов» ----------
    private void SpawnCrystal()
    {
        Vector2 p = Random.insideUnitCircle * 4f;
        var c = new Crystal();
        c.T = Prim(PrimitiveType.Cube, _world, new Vector3(p.x, 0.9f, p.y), new Vector3(0.6f, 0.6f, 0.6f), new Color(0.75f, 0.3f, 1f));
        c.BasePos = c.T.localPosition;
        c.Phase = Random.value * Mathf.PI * 2f;
        _crystals.Add(c);
    }

    private Crystal NearestCrystal(Vector2 from, float maxDist)
    {
        Crystal best = null;
        float bestD = maxDist;
        foreach (var c in _crystals)
        {
            float d = Vector2.Distance(from, Flat(c.T.position));
            if (d < bestD)
            {
                bestD = d;
                best = c;
            }
        }
        return best;
    }

    private void UpdateCrystals(float dt)
    {
        foreach (var c in _crystals)
        {
            c.T.localRotation = Quaternion.Euler(45f, Time.time * 90f, 0f);
            c.T.localPosition = c.BasePos + Vector3.up * (Mathf.Sin(Time.time * 3f + c.Phase) * 0.15f);
        }

        for (int i = _crystals.Count - 1; i >= 0; i--)
        {
            Vector2 cp = Flat(_crystals[i].T.position);
            Goose taker = null;
            foreach (var g in _geese)
            {
                if (!g.Alive) continue;
                if (Vector2.Distance(cp, Flat(g.Root.position)) < CrystalPickupRadius)
                {
                    taker = g;
                    break;
                }
            }
            if (taker == null) continue;

            taker.Crystals++;
            if (taker.IsPlayer) _playerScore++;
            else _enemyScore++;

            Destroy(_crystals[i].T.gameObject);
            _crystals.RemoveAt(i);
        }

        _crystalTimer -= dt;
        if (_crystalTimer <= 0f)
        {
            _crystalTimer = CrystalSpawnInterval;
            if (_crystals.Count < MaxCrystals) SpawnCrystal();
        }
    }

    private void UpdateHolds(float dt)
    {
        int enemyCarry = 0;
        foreach (var g in _geese)
        {
            if (!g.IsPlayer) enemyCarry += g.Crystals;
        }

        _playerHold = _player.Crystals >= CrystalsToWin ? _playerHold + dt : 0f;
        _enemyHold = enemyCarry >= CrystalsToWin ? _enemyHold + dt : 0f;

        if (_playerHold >= HoldToWin) EndMatch(true);
        else if (_enemyHold >= HoldToWin) EndMatch(false);
    }

    private void EndMatch(bool won)
    {
        _state = won ? GameState.Won : GameState.Lost;
        _resultText.text = won
            ? $"Победа!\nСчет {_playerScore} : {_enemyScore}"
            : $"Поражение\nСчет {_playerScore} : {_enemyScore}";
        _resultPanel.SetActive(true);
    }

    // ---------- Главный цикл ----------
    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        if (_state == GameState.Playing)
        {
            UpdatePlayer(dt);
            UpdateEnemies(dt);
            UpdateCrystals(dt);
            UpdateHolds(dt);
        }

        UpdateRecharge(dt);
        UpdateRespawns(dt);
        UpdateProjectiles(dt);
        UpdateEffects(dt);
        UpdateGooseVisuals(dt);
        UpdateBars();
        UpdateCamera();
        UpdateHud();
    }

    // ---------- Виртуальный джойстик ----------
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public Vector2 Value { get; private set; }
        public bool TapPending;

        private RectTransform _area;
        private RectTransform _knob;
        private float _radius;
        private float _pressTime;
        private float _maxOffset;

        public void Init(RectTransform knob, float radius)
        {
            _area = (RectTransform)transform;
            _knob = knob;
            _radius = radius;
        }

        public void OnPointerDown(PointerEventData e)
        {
            _pressTime = Time.unscaledTime;
            _maxOffset = 0f;
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, e.position, e.pressEventCamera, out local))
                return;
            Vector2 v = Vector2.ClampMagnitude(local / _radius, 1f);
            Value = v;
            _maxOffset = Mathf.Max(_maxOffset, v.magnitude);
            _knob.anchoredPosition = v * _radius;
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (Time.unscaledTime - _pressTime < 0.25f && _maxOffset < 0.15f)
                TapPending = true;
            Value = Vector2.zero;
            _knob.anchoredPosition = Vector2.zero;
        }
    }
}
