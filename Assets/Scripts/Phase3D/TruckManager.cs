using System.Collections.Generic;
using UnityEngine;

public class TruckManager : MonoBehaviour
{
    public static TruckManager Instance { get; private set; }

    public Grid3DManager grid;
    public List<Item3DController> items = new();

    [Header("Container")]
    public GameObject containerBody;

    Item3DController _selected;
    int _placedCount = 0;

    void Awake()
    {
        Instance = this;
        if (grid == null) grid = GetComponent<Grid3DManager>();
    }

    void Start()
    {
        if (containerBody != null)
            containerBody.SetActive(false);

        if (items.Count == 0)
        {
            items.AddRange(FindObjectsOfType<Item3DController>());
            Debug.Log($"[TruckManager] アイテム自動検出: {items.Count}件");
        }
        Debug.Log($"[TruckManager] 管理アイテム数: {items.Count}");
    }

    public void SelectItem(Item3DController item)
    {
        _selected?.SetHighlight(false);
        _selected = item;
        _selected?.SetHighlight(true);
    }

    public Item3DController GetSelected() => _selected;

    public void OnItemPlaced(Item3DController item)
    {
        _selected?.SetHighlight(false);
        _selected = null;
        _placedCount++;
        Debug.Log($"[TruckManager] 配置済み {_placedCount} / {items.Count}");
        if (_placedCount >= items.Count && items.Count > 0)
        {
            if (containerBody != null)
                containerBody.SetActive(true);
            GameManager.Instance?.OnTruckLoadingComplete();
        }
    }
}