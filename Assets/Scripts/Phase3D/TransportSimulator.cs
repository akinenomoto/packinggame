using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 荷崩れ確認用の最小プロトタイプ（既存スクリプトは変更しない）。
/// Tキー：輸送テスト開始（加速→巡航→急停車）／Yキー：元の位置に戻す。
/// 配置済み(IsPlaced)のアイテムにだけ物理を与え、荷台(truckRoot)を Kinematic で動かす。
/// </summary>
public class TransportSimulator : MonoBehaviour
{
    [Header("参照")]
    [Tooltip("荷台の床・壁を子に持つ親（Truck_Skin01）")]
    public Transform truckRoot;
    [Tooltip("荷台を覆う外装（Container_Body の GameObject）。走行中は表示し、停止したら隠して中を見せる。空なら TruckManager の Container Body を使う")]
    public GameObject containerBody;
    [Tooltip("荷物の位置判定に使うグリッド。空なら自動で探す")]
    public Grid3DManager grid;

    [Header("飛び出し防止の見えない壁")]
    public bool useWalls = true;
    [Tooltip("グリッドの外側に足す余白 [m]（家具が枠より大きい分）")]
    public float wallMargin = 0.6f;
    [Tooltip("グリッドの上に足す高さ [m]")]
    public float ceilingExtra = 1.5f;

    [Header("走行パラメータ")]
    [Tooltip("トラックの進行方向（ワールド）。逆に動くときは (0,0,-1) にする")]
    public Vector3 forwardDir = Vector3.forward;
    public float cruiseSpeed = 6f;   // 巡航速度 [m/s]
    public float accelTime = 2f;     // 加速時間 [s]
    public float cruiseTime = 2f;    // 巡航時間 [s]
    public float brakeTime = 0.8f;   // 減速（急停車）時間 [s]：短いほど急ブレーキ
    public float holdTime = 2f;      // 停止後の観察時間 [s]

    [Header("物理設定")]
    public float itemFriction = 0.6f;
    [Tooltip("体積(m^3)あたりの質量。重量データができるまでの仮値")]
    public float massPerCubicMeter = 20f;
    public float minMass = 0.5f;
    public int solverIterations = 12;

    [Header("荷崩れ判定のしきい値")]
    public float movedThreshold = 0.5f;  // 荷台上での移動量 [m]
    public float tiltThreshold = 30f;    // 傾き [度]

    [Header("スコア表示")]
    public bool showScore = true;
    [Tooltip("ずれた荷物の得点割合（無事=1、転倒=0）")]
    [Range(0f, 1f)] public float movedPointRatio = 0.5f;

    [Header("キー")]
    public KeyCode startKey = KeyCode.T;
    public KeyCode resetKey = KeyCode.Y;

    class ItemState
    {
        public Item3DController item;
        public Vector3 startPos;
        public Quaternion startRot;
        public Vector3 startLocalInTruck;
        public Vector3 startUp;
        public readonly List<Collider> disabled = new List<Collider>();
        public BoxCollider added;
        public Rigidbody rb;
        public PhysicsMaterial mat;
        public float mass;
        public float weight = 1f;
    }

    readonly List<ItemState> _states = new List<ItemState>();
    Rigidbody _truckRb;
    bool _addedTruckRb;
    bool _truckWasKinematic;
    Vector3 _truckStartPos;
    Quaternion _truckStartRot;
    PhysicsMaterial _mat;
    bool _running;
    bool _active;      // 物理を与えた状態かどうか
    bool _containerWasActive;
    GameObject _container;
    GameObject _walls;
    readonly List<Collider> _containerColliders = new List<Collider>();
    bool _insideShown;
    float _t;
    float _dist;
    bool _reported;
    int _score;
    readonly List<string> _lines = new List<string>();
    GUIStyle _titleStyle, _bodyStyle, _bigStyle;

    public bool IsActive => _active;   // 輸送テスト中（Tで開始〜Yで戻すまで）
    public Transform TruckRoot => truckRoot;

    float TotalTime => accelTime + cruiseTime + brakeTime + holdTime;

    void Update()
    {
        if (Input.GetKeyDown(startKey) && !_running && !_active) StartTransport();
        if (Input.GetKeyDown(resetKey)) ResetAll();
    }

    void StartTransport()
    {
        if (truckRoot == null)
        {
            Debug.LogWarning("[Transport] Truck Root が未設定です（Truck_Skin01 を割り当ててください）");
            return;
        }

        var items = FindObjectsByType<Item3DController>(FindObjectsSortMode.None);
        _states.Clear();
        foreach (var it in items)
        {
            if (!it.IsPlaced) continue;
            _states.Add(new ItemState
            {
                item = it,
                startPos = it.transform.position,
                startRot = it.transform.rotation,
                startLocalInTruck = truckRoot.InverseTransformPoint(it.transform.position),
                startUp = it.transform.up
            });
        }
        if (_states.Count == 0)
        {
            Debug.Log("[Transport] 配置済みのアイテムがありません。先にトラックへ積んでください");
            return;
        }

        Physics.defaultSolverIterations = solverIterations;
        _mat = new PhysicsMaterial("TransportItem")
        {
            dynamicFriction = itemFriction,
            staticFriction = itemFriction + 0.1f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Maximum
        };

        // 荷台：Kinematic にして MovePosition で動かす
        _truckRb = truckRoot.GetComponent<Rigidbody>();
        _addedTruckRb = false;
        if (_truckRb == null)
        {
            _truckRb = truckRoot.gameObject.AddComponent<Rigidbody>();
            _addedTruckRb = true;
        }
        _truckWasKinematic = _truckRb.isKinematic;
        _truckRb.isKinematic = true;
        _truckRb.interpolation = RigidbodyInterpolation.Interpolate;
        _truckStartPos = _truckRb.position;
        _truckStartRot = _truckRb.rotation;

        if (useWalls) BuildWalls();
        foreach (var st in _states) AddItemPhysics(st);

        // 走行中は外装を表示する（外装のコライダーは荷物に干渉しないよう輸送中だけ無効化）
        _container = ResolveContainer();
        _containerColliders.Clear();
        if (_container != null)
        {
            _containerWasActive = _container.activeSelf;
            foreach (var c in _container.GetComponentsInChildren<Collider>(true))
                if (c.enabled) { c.enabled = false; _containerColliders.Add(c); }
            _container.SetActive(true);
        }
        else Debug.LogWarning("[Transport] Container Body が見つかりません（Inspectorで割り当ててください）");
        _insideShown = false;

        _t = 0f;
        _dist = 0f;
        _reported = false;
        _lines.Clear();
        _running = true;
        _active = true;
        Debug.Log($"[Transport] 開始：{_states.Count} 個のアイテム（Yキーで元に戻す）");
    }

    // 使える Container を探す。破棄済み・不正な参照は読み飛ばし、どれを使ったかログに出す
    GameObject ResolveContainer()
    {
        var cands = new List<(string label, GameObject go)>();
        cands.Add(("TransportSimulator.containerBody", containerBody));
        if (TruckManager.Instance != null)
            cands.Add(("TruckManager.containerBody", TruckManager.Instance.containerBody));
        foreach (var (label, go) in cands)
        {
            try
            {
                if (go == null) continue;
                bool _ = go.activeSelf; // 触れるか確認
                Debug.Log($"[Transport] Container：{label} = {go.name}（scene={go.scene.name}, activeSelf={go.activeSelf}）");
                return go;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Transport] {label} は使えません（{e.GetType().Name}）。次の候補を試します");
            }
        }
        return null;
    }

    // グリッド範囲を囲む見えない壁（床・天井・4面）を荷台の子として作る
    void BuildWalls()
    {
        var g = grid;
        if (g == null && TruckManager.Instance != null) g = TruckManager.Instance.grid;
        if (g == null) g = FindFirstObjectByType<Grid3DManager>();
        if (g == null)
        {
            Debug.LogWarning("[Transport] Grid3DManager が見つからないため壁を作れません");
            return;
        }

        Vector3 size = new Vector3(g.xSize, g.ySize, g.zSize) * g.cellSize;
        Vector3 min = g.gridOrigin;
        Vector3 max = min + size;
        float m = wallMargin, t = 1f; // t = 壁の厚み
        Vector3 c = (min + max) * 0.5f;
        float ex = size.x + 2 * m, ey = size.y + ceilingExtra, ez = size.z + 2 * m;
        float cy = min.y + ey * 0.5f;

        _walls = new GameObject("TransportWalls");
        _walls.transform.SetParent(truckRoot, true);
        _walls.transform.position = Vector3.zero;
        _walls.transform.rotation = Quaternion.identity;
        _walls.transform.localScale = Vector3.one;

        // 親(truckRoot)のスケールを打ち消して、ワールド寸法どおりの壁にする
        AddWall("Floor",  new Vector3(c.x, min.y - t * 0.5f, c.z), new Vector3(ex + 2 * t, t, ez + 2 * t));
        AddWall("Ceil",   new Vector3(c.x, min.y + ey + t * 0.5f, c.z), new Vector3(ex + 2 * t, t, ez + 2 * t));
        AddWall("Left",   new Vector3(c.x - ex * 0.5f - t * 0.5f, cy, c.z), new Vector3(t, ey + 2 * t, ez + 2 * t));
        AddWall("Right",  new Vector3(c.x + ex * 0.5f + t * 0.5f, cy, c.z), new Vector3(t, ey + 2 * t, ez + 2 * t));
        AddWall("Back",   new Vector3(c.x, cy, c.z - ez * 0.5f - t * 0.5f), new Vector3(ex + 2 * t, ey + 2 * t, t));
        AddWall("Front",  new Vector3(c.x, cy, c.z + ez * 0.5f + t * 0.5f), new Vector3(ex + 2 * t, ey + 2 * t, t));
        Debug.Log($"[Transport] 見えない壁を作成：範囲 {ex:F1} x {ey:F1} x {ez:F1}（余白 {m}）");
    }

    void AddWall(string name, Vector3 worldCenter, Vector3 worldSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_walls.transform, true);
        go.transform.position = worldCenter;
        go.transform.rotation = Quaternion.identity;
        Vector3 ls = go.transform.lossyScale;
        go.transform.localScale = new Vector3(
            worldSize.x / Mathf.Max(1e-4f, Mathf.Abs(ls.x)),
            worldSize.y / Mathf.Max(1e-4f, Mathf.Abs(ls.y)),
            worldSize.z / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
        var bc = go.AddComponent<BoxCollider>();
        bc.size = Vector3.one;
        bc.sharedMaterial = _mat;
    }

    void AddItemPhysics(ItemState st)
    {
        var root = st.item.transform;

        // 既存コライダー（クリック選択用など）は輸送中だけ無効化し、全体を覆う BoxCollider を足す
        foreach (var c in root.GetComponentsInChildren<Collider>())
        {
            if (c.enabled) { c.enabled = false; st.disabled.Add(c); }
        }

        Bounds lb = LocalBounds(root);
        var box = root.gameObject.AddComponent<BoxCollider>();
        box.center = lb.center;
        box.size = lb.size;
        var data = root.GetComponent<ItemPhysicsData>();
        if (data != null)
        {
            // 荷物ごとの摩擦（重さ・摩擦はアイテムの ItemPhysicsData から）
            st.mat = new PhysicsMaterial("TransportItem_" + root.name)
            {
                dynamicFriction = data.friction,
                staticFriction = data.friction + 0.1f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };
            box.sharedMaterial = st.mat;
        }
        else box.sharedMaterial = _mat;
        st.added = box;

        var rb = root.gameObject.AddComponent<Rigidbody>();
        Vector3 ls = root.lossyScale;
        float volume = Mathf.Abs(lb.size.x * ls.x * lb.size.y * ls.y * lb.size.z * ls.z);
        rb.mass = data != null ? Mathf.Max(0.1f, data.mass) : Mathf.Max(minMass, volume * massPerCubicMeter);
        st.mass = rb.mass;
        st.weight = data != null ? Mathf.Max(0f, data.scoreWeight) : 1f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        st.rb = rb;
    }

    // Renderer の範囲を root のローカル空間でまとめた Bounds
    static Bounds LocalBounds(Transform root)
    {
        bool first = true;
        Bounds b = new Bounds();
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            Bounds wb = r.bounds;
            Vector3 c = wb.center, e = wb.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3(
                    (i & 1) == 0 ? -e.x : e.x,
                    (i & 2) == 0 ? -e.y : e.y,
                    (i & 4) == 0 ? -e.z : e.z);
                Vector3 lp = root.InverseTransformPoint(corner);
                if (first) { b = new Bounds(lp, Vector3.zero); first = false; }
                else b.Encapsulate(lp);
            }
        }
        return b;
    }

    float Speed(float t)
    {
        if (t < accelTime) return cruiseSpeed * (t / Mathf.Max(0.01f, accelTime));
        t -= accelTime;
        if (t < cruiseTime) return cruiseSpeed;
        t -= cruiseTime;
        if (t < brakeTime) return cruiseSpeed * (1f - t / Mathf.Max(0.01f, brakeTime));
        return 0f;
    }

    void FixedUpdate()
    {
        if (!_running) return;

        float dt = Time.fixedDeltaTime;
        _t += dt;
        _dist += Speed(_t) * dt;
        _truckRb.MovePosition(_truckStartPos + forwardDir.normalized * _dist);

        // 停止したら外装を隠して、荷台の中の様子が見えるようにする
        if (!_insideShown && _t >= accelTime + cruiseTime + brakeTime)
        {
            _insideShown = true;
            if (_container != null) _container.SetActive(false);
        }

        if (_t >= TotalTime)
        {
            _running = false;
            Report();
        }
    }

    void Report()
    {
        int moved = 0, tilted = 0;
        float points = 0f, totalWeight = 0f;
        _lines.Clear();
        foreach (var st in _states)
        {
            Vector3 nowLocal = truckRoot.InverseTransformPoint(st.item.transform.position);
            float d = (nowLocal - st.startLocalInTruck).magnitude;
            float tilt = Vector3.Angle(st.item.transform.up, st.startUp);
            bool isMoved = d > movedThreshold;
            bool isTilted = tilt > tiltThreshold;
            if (isMoved) moved++;
            if (isTilted) tilted++;
            points += st.weight * (isTilted ? 0f : (isMoved ? movedPointRatio : 1f));
            totalWeight += st.weight;
            _lines.Add($"{st.item.name} ({st.mass:F0}kg)   " + (isTilted ? "転倒" : (isMoved ? "ずれた" : "無事")));
            Debug.Log($"[Transport] {st.item.name}: 荷台上の移動 {d:F2} / 傾き {tilt:F0}°"
                      + (isMoved ? " 【移動】" : "") + (isTilted ? " 【転倒】" : ""));
        }
        _score = Mathf.RoundToInt(100f * points / Mathf.Max(0.0001f, totalWeight));
        _reported = true;
        Debug.Log($"[Transport] スコア {_score} 点");
        Debug.Log($"[Transport] 結果：{_states.Count} 個中 移動 {moved} 個 / 転倒 {tilted} 個（Yキーで元に戻す）");
    }

    void OnGUI()
    {
        if (!showScore || !_active) return;
        if (_titleStyle == null)
        {
            _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
            _bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 18 };
            _bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 48, fontStyle = FontStyle.Bold };
        }
        float h = _reported ? 140f + _lines.Count * 26f : 70f;
        GUI.Box(new Rect(20, 20, 320, h), GUIContent.none);
        if (!_reported)
        {
            GUI.Label(new Rect(36, 30, 290, 36), "輸送中…", _titleStyle);
            return;
        }
        GUI.Label(new Rect(36, 26, 290, 32), "輸送結果", _titleStyle);
        GUI.Label(new Rect(36, 56, 290, 64), $"{_score} 点", _bigStyle);
        for (int i = 0; i < _lines.Count; i++)
            GUI.Label(new Rect(36, 124 + i * 26, 290, 26), _lines[i], _bodyStyle);
    }

    void ResetAll()
    {
        _running = false;
        if (!_active) return;

        foreach (var st in _states)
        {
            if (st.mat != null) Destroy(st.mat);
            if (st.rb != null)
            {
                st.rb.isKinematic = true;
                Destroy(st.rb);
            }
            if (st.added != null) Destroy(st.added);
            foreach (var c in st.disabled) if (c != null) c.enabled = true;
            st.item.transform.SetPositionAndRotation(st.startPos, st.startRot);
        }

        if (_truckRb != null)
        {
            truckRoot.SetPositionAndRotation(_truckStartPos, _truckStartRot);
            if (_addedTruckRb) Destroy(_truckRb);
            else _truckRb.isKinematic = _truckWasKinematic;
        }

        if (_walls != null) Destroy(_walls);
        _walls = null;
        foreach (var c in _containerColliders) if (c != null) c.enabled = true;
        _containerColliders.Clear();
        if (_container != null) _container.SetActive(_containerWasActive);

        _states.Clear();
        _reported = false;
        _lines.Clear();
        _active = false;
        Debug.Log("[Transport] 元の位置に戻しました");
    }
}