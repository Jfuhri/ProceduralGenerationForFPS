using UnityEngine;
using System.Collections.Generic;
using UnityEditor;

[ExecuteInEditMode]
public class TownGenerator : MonoBehaviour
{
    [Header("Town Settings")]
    public int minBuildings = 5;
    public int maxBuildings = 15;
    public float buildingSpacing = 5f;

    [Header("Terrain & River References")]
    public SmoothPlayAreaBarrierTerrain terrainGenerator;
    public TerrainFollowingRiverGenerator riverGenerator;

    [Header("Building Prefabs")]
    public List<GameObject> buildingPrefabs = new List<GameObject>();

    [Header("Building Rotation Offset")]
    [Tooltip("Applies an additional rotation to all spawned buildings (e.g., fix prefab orientation).")]
    public Vector3 buildingRotationOffset = Vector3.zero;

    [Header("Gizmo Settings")]
    public Color townGizmoColor = new Color(1, 1, 0, 0.5f);

    private List<GameObject> spawnedBuildings = new List<GameObject>();
    private System.Random prng;

    private void OnEnable()
    {
        SmoothPlayAreaBarrierTerrain.OnTerrainGenerated += DeleteExistingTowns;
    }

    private void OnDisable()
    {
        SmoothPlayAreaBarrierTerrain.OnTerrainGenerated -= DeleteExistingTowns;
    }

    [ContextMenu("Generate Town")]
    public void GenerateTown()
    {
        if (terrainGenerator == null || buildingPrefabs.Count == 0) return;

        DeleteExistingTowns(terrainGenerator); // Clear previous buildings

        prng = new System.Random();

        int buildingCount = Random.Range(minBuildings, maxBuildings + 1);
        Vector3 center = terrainGenerator.GetTerrainCenter();

        int attempts = 0;
        int placed = 0;

        while (placed < buildingCount && attempts < buildingCount * 10)
        {
            attempts++;

            // Pick a random position around center
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = Random.Range(0f, terrainGenerator.PlayableRadius);
            Vector3 candidatePos = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;

            // Sample terrain height
            candidatePos.y = terrainGenerator.GetHeightAtPoint(candidatePos);

            // Check terrain slope (avoid steep areas)
            if (!IsTerrainSuitable(candidatePos)) continue;

            // Prefer plains patches slightly
            if (terrainGenerator.IsInsidePlains(candidatePos))
            {
                if (Random.value > 0.8f) continue; // Slightly bias placement in plains
            }

            // Avoid rivers
            if (IsNearRiver(candidatePos)) continue;

            // Avoid placing too close to other buildings
            if (IsNearOtherBuilding(candidatePos)) continue;

            // Pick random prefab
            GameObject prefab = buildingPrefabs[Random.Range(0, buildingPrefabs.Count)];
            GameObject building = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            building.transform.position = candidatePos;

            // Apply rotation offset + random Y rotation
            Quaternion randomRotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            building.transform.rotation = randomRotation * Quaternion.Euler(buildingRotationOffset);

            building.transform.parent = transform;

            spawnedBuildings.Add(building);
            placed++;
        }
    }

    private bool IsTerrainSuitable(Vector3 position)
    {
        float heightCenter = terrainGenerator.GetHeightAtPoint(position);
        float heightOffset = 1f;
        float dx = terrainGenerator.GetHeightAtPoint(position + new Vector3(heightOffset, 0, 0));
        float dz = terrainGenerator.GetHeightAtPoint(position + new Vector3(0, 0, heightOffset));
        float slope = Mathf.Max(Mathf.Abs(dx - heightCenter), Mathf.Abs(dz - heightCenter));
        return slope < 0.2f; // Adjust threshold for "steepness"
    }

    private bool IsNearOtherBuilding(Vector3 position)
    {
        foreach (var building in spawnedBuildings)
        {
            if (Vector3.Distance(building.transform.position, position) < buildingSpacing)
                return true;
        }
        return false;
    }

    private bool IsNearRiver(Vector3 position)
    {
        if (riverGenerator == null) return false;

        foreach (var path in riverGenerator.GetRiverPaths())
        {
            foreach (var point in path)
            {
                float radius = 3f;
                if (Vector3.Distance(position, point) < radius + buildingSpacing)
                    return true;
            }
        }
        return false;
    }

    private void DeleteExistingTowns(SmoothPlayAreaBarrierTerrain terrain)
    {
        for (int i = spawnedBuildings.Count - 1; i >= 0; i--)
        {
            if (spawnedBuildings[i] != null)
            {
#if UNITY_EDITOR
                DestroyImmediate(spawnedBuildings[i]);
#else
                Destroy(spawnedBuildings[i]);
#endif
            }
        }
        spawnedBuildings.Clear();
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = townGizmoColor;
        foreach (var building in spawnedBuildings)
        {
            if (building != null)
                Gizmos.DrawWireCube(building.transform.position, new Vector3(3, 3, 3));
        }
    }
}
