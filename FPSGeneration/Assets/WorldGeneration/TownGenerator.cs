using UnityEngine;
using System.Collections.Generic;

[ExecuteInEditMode]
public class TownGenerator : MonoBehaviour
{
    [Header("Terrain & River References")]
    public SmoothPlayAreaBarrierTerrain terrainGenerator;
    public TerrainFollowingRiverGenerator riverGenerator;

    [Header("Town Settings")]
    public int minBuildings = 5;
    public int maxBuildings = 15;
    public float minDistanceFromRiver = 10f;
    public float minDistanceFromEdge = 20f;

    [Header("Building Prefabs")]
    public GameObject[] buildingPrefabs;

    [Header("Gizmo Settings")]
    public Color townGizmoColor = new Color(1f, 0.5f, 0f, 0.4f);

    // Track generated buildings
    private List<GameObject> generatedBuildings = new List<GameObject>();
    private List<Vector3> buildingPositions = new List<Vector3>();

    [ContextMenu("Generate Town")]
    public void GenerateTown()
    {
        if (terrainGenerator == null || terrainGenerator.terrains.Length == 0)
        {
            Debug.LogWarning("Terrain generator not assigned or has no terrains.");
            return;
        }

        if (buildingPrefabs.Length == 0)
        {
            Debug.LogWarning("No building prefabs assigned.");
            return;
        }

        // Destroy previously generated buildings
        foreach (var building in generatedBuildings)
        {
            if (building != null) DestroyImmediate(building);
        }
        generatedBuildings.Clear();
        buildingPositions.Clear();

        Vector3 terrainCenter = terrainGenerator.GetTerrainCenter();
        int numBuildings = Random.Range(minBuildings, maxBuildings + 1);

        int attempts = 0;
        int placed = 0;

        while (placed < numBuildings && attempts < numBuildings * 10)
        {
            attempts++;

            // Random candidate position within playable radius
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(terrainGenerator.minSpawnDistance, terrainGenerator.maxSpawnDistance);
            Vector3 candidate = terrainCenter + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;

            // Get height from terrain
            candidate.y = SampleTerrainHeight(candidate);

            // Skip if too close to river
            if (IsNearRiver(candidate)) continue;

            // Skip if too close to terrain edge
            if (Vector2.Distance(new Vector2(candidate.x, candidate.z),
                                 new Vector2(terrainCenter.x, terrainCenter.z)) > terrainGenerator.PlayableRadius - minDistanceFromEdge)
                continue;

            // Optional: slightly prefer plains biome
            if (IsInPlains(candidate) && Random.value < 0.8f)
            {
                // Accept plains with higher priority
            }

            // Skip if overlapping existing buildings
            bool overlaps = false;
            foreach (var pos in buildingPositions)
            {
                if (Vector3.Distance(candidate, pos) < 5f) // minimal spacing
                {
                    overlaps = true;
                    break;
                }
            }
            if (overlaps) continue;

            // Place building
            GameObject prefab = buildingPrefabs[Random.Range(0, buildingPrefabs.Length)];
            GameObject buildingInstance = Instantiate(prefab, candidate, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
            generatedBuildings.Add(buildingInstance);
            buildingPositions.Add(candidate);
            placed++;
        }

        Debug.Log($"Generated town with {placed} buildings (attempted {attempts} placements).");
    }

    private bool IsNearRiver(Vector3 pos)
    {
        if (riverGenerator == null || riverGenerator.RiverPaths == null) return false;

        foreach (var path in riverGenerator.RiverPaths)
        {
            foreach (var point in path)
            {
                if (Vector3.Distance(pos, point) < minDistanceFromRiver) return true;
            }
        }
        return false;
    }

    private bool IsInPlains(Vector3 pos)
    {
        if (terrainGenerator == null || terrainGenerator.plainsCenters == null) return false;

        for (int i = 0; i < terrainGenerator.plainsCenters.Count; i++)
        {
            if (Vector3.Distance(pos, terrainGenerator.plainsCenters[i]) <= terrainGenerator.plainsRadii[i])
                return true;
        }
        return false;
    }

    private float SampleTerrainHeight(Vector3 worldPos)
    {
        foreach (var terrain in terrainGenerator.terrains)
        {
            if (terrain == null) continue;
            Vector3 localPos = worldPos - terrain.transform.position;
            if (localPos.x < 0 || localPos.x > terrain.terrainData.size.x ||
                localPos.z < 0 || localPos.z > terrain.terrainData.size.z) continue;

            float normalizedX = Mathf.Clamp01(localPos.x / terrain.terrainData.size.x);
            float normalizedZ = Mathf.Clamp01(localPos.z / terrain.terrainData.size.z);
            return terrain.terrainData.GetInterpolatedHeight(normalizedX, normalizedZ) + terrain.transform.position.y;
        }
        return worldPos.y;
    }

    private void OnDrawGizmosSelected()
    {
        if (generatedBuildings == null) return;

        Gizmos.color = townGizmoColor;
        foreach (var building in generatedBuildings)
        {
            if (building != null)
                Gizmos.DrawWireCube(building.transform.position, Vector3.one * 5f);
        }
    }
}
