using UnityEngine;

/// <summary>
/// 荷物ごとの重さ・すべりやすさ（輸送テスト用）。アイテムのルートに付ける。
/// 付いていない荷物は、TransportSimulator の仮値（体積から計算）が使われる。
/// </summary>
public class ItemPhysicsData : MonoBehaviour
{
    [Tooltip("重さ [kg]")]
    public float mass = 5f;
    [Tooltip("摩擦。大きいほど滑りにくい（段ボール 0.6 / つるつるの家具 0.3 など）")]
    [Range(0.05f, 1f)] public float friction = 0.6f;
    [Tooltip("影響の重み。スコアの計算で、この荷物の無事／転倒を何倍で数えるか")]
    public float scoreWeight = 1f;
}