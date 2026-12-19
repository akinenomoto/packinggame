using System.Collections.Generic;
using UnityEngine;

public class Item3DController : MonoBehaviour
{
    [Header("Shape")]
    public Vector3Int[] baseShape = { new Vector3Int(0, 0, 0) };

    public bool IsPlaced { get; private set; } = false;

    Renderer[] _renderers;
    Color[] _originalColors;
    int _rotY = 0; // 0,1,2,3 × 90°

    void Awake()
    {
        _renderers = GetComponentsInChildren<Renderer>();
        _originalColors = new Color[_renderers.Length];
        for (int i = 0; i < _renderers.Length; i++)
            _originalColors[i] = _renderers[i].material.color;
    }

    void OnMouseDown()
    {
        if (IsPlaced) return;
        TruckManager.Instance?.SelectItem(this);
    }

    public void SetHighlight(bool on)
    {
        for (int i = 0; i < _renderers.Length; i++)
            _renderers[i].material.color = on ? Color.yellow : _originalColors[i];
    }

    public void RotateY()
    {
        _rotY = (_rotY + 1) % 4;
        transform.rotation = Quaternion.Euler(0, _rotY * 90f, 0);
    }

    public void PlaceAt(Vector3 worldPos)
    {
        transform.position = worldPos;
        IsPlaced = true;
        SetHighlight(false);
    }

    // ピボット位置に依存せず、見た目(Renderer Bounds)を占有マスの床面・中央に合わせて配置する
    public void PlaceInCells(List<Vector3Int> cells, Grid3DManager grid, string extra = "")
    {
        // 占有マスの外接範囲(ワールド座標)
        Vector3Int min = cells[0], max = cells[0];
        foreach (var c in cells)
        {
            min = Vector3Int.Min(min, c);
            max = Vector3Int.Max(max, c);
        }
        float cs = grid.cellSize;
        Vector3 cellMin = grid.gridOrigin + new Vector3(min.x * cs, min.y * cs, min.z * cs);
        Vector3 cellMax = grid.gridOrigin + new Vector3((max.x + 1) * cs, (max.y + 1) * cs, (max.z + 1) * cs);
        Vector3 targetCenterXZ = (cellMin + cellMax) * 0.5f;
        float targetBottomY = cellMin.y;

        // 現在の見た目の範囲
        var rs = GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);

        Vector3 delta = new Vector3(
            targetCenterXZ.x - b.center.x,
            targetBottomY - b.min.y,
            targetCenterXZ.z - b.center.z);
        transform.position += delta;

        // ★ デバッグ: 目標と実際の見た目範囲を出力
        Bounds after = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) after.Encapsulate(rs[i].bounds);
        Debug.Log($"[Place] {name} cells={cells.Count} min={min} max={max} " +
                  $"targetBottomY={targetBottomY:F2} targetCenterXZ=({targetCenterXZ.x:F2},{targetCenterXZ.z:F2}) | " +
                  $"after: bottomY={after.min.y:F2} center=({after.center.x:F2},{after.center.z:F2}) size={after.size} | " +
                  $"scale={transform.lossyScale} gridOrigin={grid.gridOrigin} | {extra}");

        IsPlaced = true;
        SetHighlight(false);
    }

    public List<Vector3Int> GetCells(Vector3Int origin)
    {
        var cells = new List<Vector3Int>();
        foreach (var offset in baseShape)
        {
            Vector3Int rot = RotateOffset(offset, _rotY);
            cells.Add(origin + rot);
        }
        return cells;
    }

    static Vector3Int RotateOffset(Vector3Int v, int times)
    {
        for (int i = 0; i < times; i++)
            v = new Vector3Int(v.z, v.y, -v.x);
        return v;
    }
}