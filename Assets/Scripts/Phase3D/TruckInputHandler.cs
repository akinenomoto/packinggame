using UnityEngine;

public class TruckInputHandler : MonoBehaviour
{
    [Header("Truck Floor Layer")]
    public LayerMask floorLayerMask;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.R))
        {
            var sel = TruckManager.Instance?.GetSelected();
            sel?.RotateY();
        }

        if (Input.GetMouseButtonDown(0))
        {
            TryPlace();
        }
    }

    void TryPlace()
 {
    var selected = TruckManager.Instance?.GetSelected();
    if (selected == null) return;

    Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);

    if (Physics.Raycast(ray, out RaycastHit checkHit, 100f))
        if (checkHit.collider.GetComponentInParent<Item3DController>() != null) return;

    if (!Physics.Raycast(ray, out RaycastHit hit, 100f, floorLayerMask)) return;

    var grid = TruckManager.Instance.grid;
    Vector3Int cell = grid.WorldToCell(hit.point);

    // アイテムが占める全列でMAX dropYを求める
    var testCells = selected.GetCells(new Vector3Int(cell.x, 0, cell.z));
    int dropY = 0;
    foreach (var c in testCells)
    {
        int colY = grid.FindDropRow(c.x, c.z);
        if (colY < 0) { Debug.Log("グリッド外 or 満杯"); return; }
        dropY = Mathf.Max(dropY, colY);
    }

    Vector3Int origin = new Vector3Int(cell.x, dropY, cell.z);
    var cells = selected.GetCells(origin);

    if (!grid.CanPlace(cells)) { Debug.Log("配置できません"); return; }

    grid.Place(cells);
    Vector3 worldPos = grid.CellToWorld(origin);
    selected.PlaceAt(worldPos);
    TruckManager.Instance.OnItemPlaced(selected);
 }
}
