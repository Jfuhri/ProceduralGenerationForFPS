using UnityEngine;
using System.Collections.Generic;
using System.Linq;

[ExecuteInEditMode]
public class TerrainFollowingRiverGenerator : MonoBehaviour
{
    [Header("Terrain Generator Reference")]
    public SmoothPlayAreaBarrierTerrain terrainGenerator;

    [Header("River Settings")]
    public int numberOfRivers = 2;
    public int maxSteps = 50;
    public float stepLength = 5f;
    public float curvatureStrength = 2f;
    public int lookAheadSteps = 3; // Number of steps to check ahead for plains avoidance
    public float avoidanceStrength = 0.3f; // How strongly river steers away from plains

    [Header("Width Settings")]
    public float minWidth = 3f;
    public float maxWidth = 6f;

    [Header("River Spawn & Target")]
    public float riverSpawnRadius = 20f;
    public Vector3 riverTargetPosition = Vector3.zero;
    public float minRiverSpacing = 15f;

    [Header("Smoothing Settings")]
    public int smoothingRadius = 6;
    [Range(0.01f, 5f)]
    public float smoothingFalloffPercent = 2f;

    [Header("Riverbed Settings")]
    public float riverbedDepth = 0.2f;
    public int riverbedSmoothingRadius = 3;

    [Header("Gizmo Settings")]
    public Color riverPathColor = Color.cyan;

    public List<List<Vector3>> riverPaths = new List<List<Vector3>>();
    public List<List<Vector3>> RiverPaths => riverPaths;

    // Add this at the bottom of your TerrainFollowingRiverGenerator class
    public List<List<Vector3>> GetRiverPaths()
    {
        return riverPaths;
    }


    [ContextMenu("Generate Rivers")]
    public void GenerateRivers()
    {
        if (terrainGenerator == null || terrainGenerator.terrains == null || terrainGenerator.terrains.Length == 0)
        {
            Debug.LogWarning("Terrain generator not assigned or has no terrains.");
            return;
        }

        riverPaths.Clear();
        Vector3 center = transform.position;

        int attempts = 0;
        int generated = 0;
        while (generated < numberOfRivers && attempts < numberOfRivers * 5)
        {
            attempts++;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 startPoint = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * riverSpawnRadius;
            startPoint.y = SampleTerrainHeight(startPoint);

            bool tooClose = false;
            foreach (var path in riverPaths)
            {
                if (path.Count > 0 && Vector3.Distance(path[0], startPoint) < minRiverSpacing)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;

            GenerateRiver(startPoint);
            generated++;
        }

        Debug.Log($"Generated {generated} rivers flowing downhill with smooth banks and spacing.");
        GenerateRiverbeds();
    }

    private void GenerateRiver(Vector3 startPoint)
    {
        Vector3 targetPoint = transform.position + riverTargetPosition;
        List<Vector3> pathPoints = new List<Vector3>();
        Vector3 currentPos = startPoint;

        for (int step = 0; step < maxSteps; step++)
        {
            Vector3 toTarget = targetPoint - currentPos;
            float distanceToTarget = toTarget.magnitude;
            if (distanceToTarget < 1f) break;

            Vector3 direction = toTarget.normalized;
            Vector3 perpendicular = Vector3.Cross(direction, Vector3.up).normalized;
            float maxSideOffset = Mathf.Lerp(curvatureStrength, 0f, 1f - (distanceToTarget / (riverSpawnRadius * 2f)));
            float offset = Random.Range(-maxSideOffset, maxSideOffset);

            Vector3 nextPos = currentPos + direction * Mathf.Min(stepLength, distanceToTarget) + perpendicular * offset;

            // --- Plains avoidance with lookahead ---
            if (terrainGenerator.plainsCenters != null && terrainGenerator.plainsRadii != null)
            {
                Vector3 lookPos = nextPos;
                for (int la = 0; la < lookAheadSteps; la++)
                {
                    foreach (var plainsIndex in Enumerable.Range(0, terrainGenerator.plainsCenters.Count))
                    {
                        Vector3 plainsCenter = terrainGenerator.plainsCenters[plainsIndex];
                        float plainsRadius = terrainGenerator.plainsRadii[plainsIndex];

                        float dist = Vector2.Distance(new Vector2(lookPos.x, lookPos.z), new Vector2(plainsCenter.x, plainsCenter.z));
                        if (dist < plainsRadius)
                        {
                            Vector3 away = (lookPos - plainsCenter).normalized;
                            direction = Vector3.Lerp(direction, away, avoidanceStrength);
                            nextPos = currentPos + direction * Mathf.Min(stepLength, distanceToTarget);
                        }
                    }
                    lookPos += direction * stepLength;
                }
            }

            float terrainHeight = SampleTerrainHeight(nextPos);
            nextPos.y = Mathf.Min(currentPos.y, terrainHeight);
            currentPos = nextPos;
            pathPoints.Add(nextPos);
        }

        riverPaths.Add(pathPoints);
        CarveAndSmoothRiver(pathPoints);
    }

    private void GenerateRiverbeds()
    {
        foreach (var pathPoints in riverPaths)
        {
            foreach (Terrain terrain in terrainGenerator.terrains)
            {
                if (terrain == null) continue;
                TerrainData data = terrain.terrainData;
                int res = data.heightmapResolution;
                float[,] heights = data.GetHeights(0, 0, res, res);

                for (int i = 0; i < pathPoints.Count; i++)
                {
                    Vector3 centerPoint = pathPoints[i];
                    Vector3 localPos = centerPoint - terrain.transform.position;

                    int xCoord = Mathf.RoundToInt(localPos.x / data.size.x * (res - 1));
                    int zCoord = Mathf.RoundToInt(localPos.z / data.size.z * (res - 1));
                    int radius = Mathf.RoundToInt(Mathf.Lerp(maxWidth, minWidth, (float)i / pathPoints.Count));

                    for (int x = xCoord - radius; x <= xCoord + radius; x++)
                    {
                        if (x < 0 || x >= res) continue;
                        for (int z = zCoord - radius; z <= zCoord + radius; z++)
                        {
                            if (z < 0 || z >= res) continue;

                            float dx = x - xCoord;
                            float dz = z - zCoord;
                            float dist = Mathf.Sqrt(dx * dx + dz * dz) / radius;
                            if (dist > 1f) continue;

                            for (int sx = -riverbedSmoothingRadius; sx <= riverbedSmoothingRadius; sx++)
                            {
                                int hx = Mathf.Clamp(x + sx, 0, res - 1);
                                for (int sz = -riverbedSmoothingRadius; sz <= riverbedSmoothingRadius; sz++)
                                {
                                    int hz = Mathf.Clamp(z + sz, 0, res - 1);
                                    float distance = Mathf.Sqrt(sx * sx + sz * sz);
                                    float t = Mathf.Clamp01(distance / (riverbedSmoothingRadius + 0.001f));
                                    float falloff = Mathf.Pow(1f - t, smoothingFalloffPercent);

                                    heights[hz, hx] = Mathf.Min(
                                        heights[hz, hx],
                                        (centerPoint.y - riverbedDepth - terrain.transform.position.y) / data.size.y * falloff
                                    );
                                }
                            }
                        }
                    }
                }

                data.SetHeights(0, 0, heights);
            }
        }
    }

    private float SampleTerrainHeight(Vector3 worldPos)
    {
        foreach (Terrain terrain in terrainGenerator.terrains)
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

    private void CarveAndSmoothRiver(List<Vector3> pathPoints)
    {
        foreach (Terrain terrain in terrainGenerator.terrains)
        {
            if (terrain == null) continue;
            TerrainData data = terrain.terrainData;
            int res = data.heightmapResolution;
            float[,] heights = data.GetHeights(0, 0, res, res);

            for (int i = 0; i < pathPoints.Count; i++)
            {
                Vector3 centerPoint = pathPoints[i];
                Vector3 localPos = centerPoint - terrain.transform.position;

                int xCoord = Mathf.RoundToInt(localPos.x / data.size.x * (res - 1));
                int zCoord = Mathf.RoundToInt(localPos.z / data.size.z * (res - 1));
                int radius = Mathf.RoundToInt(Mathf.Lerp(maxWidth, minWidth, (float)i / pathPoints.Count));

                for (int x = xCoord - radius; x <= xCoord + radius; x++)
                {
                    if (x < 0 || x >= res) continue;
                    for (int z = zCoord - radius; z <= zCoord + radius; z++)
                    {
                        if (z < 0 || z >= res) continue;

                        float dx = x - xCoord;
                        float dz = z - zCoord;
                        float dist = Mathf.Sqrt(dx * dx + dz * dz) / radius;
                        if (dist > 1f) continue;

                        float targetHeight = centerPoint.y;

                        for (int sx = -smoothingRadius; sx <= smoothingRadius; sx++)
                        {
                            int hx = Mathf.Clamp(x + sx, 0, res - 1);
                            for (int sz = -smoothingRadius; sz <= smoothingRadius; sz++)
                            {
                                int hz = Mathf.Clamp(z + sz, 0, res - 1);
                                float distance = Mathf.Sqrt(sx * sx + sz * sz);
                                float t = Mathf.Clamp01(distance / (smoothingRadius + 0.001f));
                                float falloff = Mathf.Pow(1f - t, smoothingFalloffPercent);

                                heights[hz, hx] = Mathf.Min(
                                    heights[hz, hx],
                                    Mathf.Lerp(heights[hz, hx], (targetHeight - terrain.transform.position.y) / data.size.y, falloff)
                                );
                            }
                        }
                    }
                }
            }

            data.SetHeights(0, 0, heights);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = transform.position;

        if (riverPaths != null)
        {
            Gizmos.color = riverPathColor;
            foreach (var path in riverPaths)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    Gizmos.DrawLine(path[i - 1], path[i]);
                }
            }
        }

        Gizmos.color = new Color(0f, 1f, 0f, 0.3f);
        Gizmos.DrawWireSphere(center, riverSpawnRadius);

        Gizmos.color = new Color(1f, 0f, 0f, 0.5f);
        Gizmos.DrawSphere(center + riverTargetPosition, 1f);
    }
}
