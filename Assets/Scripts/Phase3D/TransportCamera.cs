using UnityEngine;

/// <summary>
/// 輸送テスト中だけ、カメラがトラックについていく（既存スクリプトは変更しない）。
/// TransportSimulator が動いている間、開始時のカメラとトラックの位置関係を保ったまま追従する。
/// Yキーで元に戻すとカメラも元の位置に戻る。
/// </summary>
public class TransportCamera : MonoBehaviour
{
    public TransportSimulator simulator;
    [Tooltip("空なら Camera.main")]
    public Camera cam;
    [Tooltip("追従のなめらかさ。0 で完全に固定追従、大きいほどゆっくり")]
    public float smoothTime = 0.15f;

    bool _following;
    Vector3 _origPos;
    Vector3 _offset;
    Vector3 _vel;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (simulator == null) simulator = FindFirstObjectByType<TransportSimulator>();
    }

    void LateUpdate()
    {
        if (cam == null || simulator == null || simulator.TruckRoot == null) return;
        var t = simulator.TruckRoot;

        if (simulator.IsActive && !_following)
        {
            _following = true;
            _origPos = cam.transform.position;
            _offset = _origPos - t.position;
            _vel = Vector3.zero;
        }
        else if (!simulator.IsActive && _following)
        {
            _following = false;
            cam.transform.position = _origPos;
            return;
        }

        if (_following)
        {
            Vector3 target = t.position + _offset;
            cam.transform.position = smoothTime <= 0f
                ? target
                : Vector3.SmoothDamp(cam.transform.position, target, ref _vel, smoothTime);
        }
    }
}
