using UnityEngine;
using System.Collections.Generic;

[ExecuteInEditMode]
public class SmoothPlayAreaBarrierTerrain : MonoBehaviour
{
    [Header("Terrains to Affect")]
    public Terrain[] terrains;

    [Header("Terrain Settings")]
    public int terrainSize = 512;

    [Header("Playable Area (Inside Radius)")]
    public float insideHeight = 30f;
    public float insideScale = 40f;

    [Header("Barrier Area (Outside Radius)")]
    public float outsideHeight = 80f;
    public float outsideScale = 80f;

    [Header("Noise Settings")]
    public int octaves = 4;
    [Range(0.1f, 1f)] public float persistence = 0.5f;
    [Range(1.5f, 4f)] public float lacunarity = 2f;

    [Header("Circular Boundary")]
    [SerializeField] private float roughnessRadius = 500f;
    [SerializeField] private float edgeBlendDistance = 50f;

    [Header("Seed")]
    public int seed = 0;
    public bool randomizeSeed = true;

    [Header("Plains Settings")]
    public int numberOfPlainsPatches = 5;
    public float minPlainsRadius = 30f;
    public float maxPlainsRadius = 80f;
    public float plainsHeightOffset = 0.2f;
    public int plainsSmoothing = 6;
    public float plainsNoiseStrength = 0.02f;

    [Header("Plains Spawn Radius Constraints")]
    public float minSpawnDistance = 50f;
    public float maxSpawnDistance = 400f;

    [Header("Gizmo Settings")]
    public Color gizmoColor = new Color(1, 0, 0, 0.3f);
    public Color plainsGizmoColor = new Color(0, 1, 0, 0.4f);

    private System.Random prng;
    public List<Vector3> plainsCenters = new List<Vector3>();
    public List<float> plainsRadii = new List<float>();

    public float PlayableRadius => roughnessRadius;
    public float BarrierBlendDistance => edgeBlendDistance;

    // Event broadcast for terrain generation
    public delegate void TerrainGeneratedHandler(SmoothPlayAreaBarrierTerrain terrain);
    public static event TerrainGeneratedHandler OnTerrainGenerated;

    [ContextMenu("Generate Play Area Terrain")]
    public void GenerateTerrains()
    {
        if (terrains == null || terrains.Length == 0)
        {
            Debug.LogWarning("No terrains assigned!");
            return;
        }

        if (randomizeSeed)
            seed = Random.Range(0, 1000000);

        prng = new System.Random(seed);
        float offsetX = prng.Next(-100000, 100000);
        float offsetY = prng.Next(-100000, 100000);

        Vector3 center = GetTerrainCenter();
        float noiseScale = outsideScale;

        foreach (var terrain in terrains)
        {
            if (terrain == null) continue;

            TerrainData data = terrain.terrainData;
            data.heightmapResolution = terrainSize + 1;
            data.size = new Vector3(terrainSize, outsideHeight, terrainSize);

            float[,] heights = new float[terrainSize, terrainSize];

            for (int y = 0; y < terrainSize; y++)
            {
                for (int x = 0; x < terrainSize; x++)
                {
                    Vector3 worldPos = terrain.transform.position + new Vector3(x, 0, y);
                    float dist = Vector2.Distance(new Vector2(worldPos.x, worldPos.z), new Vector2(center.x, center.z));

                    float tBlend = Mathf.Clamp01((dist - roughnessRadius) / Mathf.Max(edgeBlendDistance, 0.001f));
                    if (dist < roughnessRadius) tBlend = 0f;
                    float smoothT = Mathf.SmoothStep(0f, 1f, tBlend);

                    float heightMultiplier = Mathf.Lerp(insideHeight, outsideHeight, smoothT);
                    float noiseAmplitudeMultiplier = Mathf.Lerp(1f, 0.2f, smoothT);

                    float noise = GenerateNoise(worldPos.x + offsetX, worldPos.z + offsetY, noiseScale) * noiseAmplitudeMultiplier;
                    heights[y, x] = Mathf.Clamp01(noise * heightMultiplier / outsideHeight);
                }
            }

            data.SetHeights(0, 0, heights);
        }

        Debug.Log($"Generated smooth play area terrain with seed: {seed}");

        // Generate plains patches
        GeneratePlainsPatches(center);

        // Broadcast terrain generated event
        OnTerrainGenerated?.Invoke(this);
    }

    private void GeneratePlainsPatches(Vector3 terrainCenter)
    {
        if (terrains == null || terrains.Length == 0) return;

        plainsCenters.Clear();
        plainsRadii.Clear();

        int successful = 0, relocated = 0, merged = 0, failed = 0;

        for (int i = 0; i < numberOfPlainsPatches; i++)
        {
            int attempts = 0;
            bool placed = false;

            while (attempts < 10 && !placed)
            {
                attempts++;
                float radius = Random.Range(minPlainsRadius, maxPlainsRadius);

                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = Random.Range(minSpawnDistance, Mathf.Min(maxSpawnDistance, roughnessRadius - edgeBlendDistance - radius));
                Vector3 candidate = terrainCenter + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;

                bool overlaps = false;

                for (int j = 0; j < plainsCenters.Count; j++)
                {
                    float dist = Vector3.Distance(candidate, plainsCenters[j]);
                    if (dist < (radius + plainsRadii[j]))
                    {
                        overlaps = true;

                        // --- Try to Relocate Before Merge ---
                        bool relocatedSuccessfully = false;
                        for (int r = 0; r < 5; r++)
                        {
                            float newAngle = Random.Range(0f, Mathf.PI * 2f);
                            float newDistance = Random.Range(minSpawnDistance, Mathf.Min(maxSpawnDistance, roughnessRadius - edgeBlendDistance - radius));
                            Vector3 newCandidate = terrainCenter + new Vector3(Mathf.Cos(newAngle), 0, Mathf.Sin(newAngle)) * newDistance;

                            if (Vector3.Distance(newCandidate, plainsCenters[j]) >= (radius + plainsRadii[j]))
                            {
                                candidate = newCandidate;
                                relocatedSuccessfully = true;
                                relocated++;
                                placed = true;
                                plainsCenters.Add(candidate);
                                plainsRadii.Add(radius);
                                successful++;
                                break;
                            }
                        }

                        // --- If relocation failed, merge instead ---
                        if (!relocatedSuccessfully)
                        {
                            merged++;

                            // Create a midpoint-based merged area
                            Vector3 mergedCenter = (candidate + plainsCenters[j]) / 2f;
                            float mergedRadius = Mathf.Max(radius, plainsRadii[j]);

                            // Instead of overwriting, we keep both plains
                            // so both will later apply their terrain flattening
                            plainsCenters.Add(mergedCenter);
                            plainsRadii.Add(mergedRadius);

                            placed = true;
                        }

                        break;
                    }
                }

                if (!overlaps)
                {
                    plainsCenters.Add(candidate);
                    plainsRadii.Add(radius);
                    placed = true;
                    successful++;
                }
            }

            if (!placed) failed++;
        }

        // --- Apply Plains Flattening (Both regular + merged contribute) ---
        foreach (var terrain in terrains)
        {
            if (terrain == null) continue;
            TerrainData data = terrain.terrainData;
            int res = data.heightmapResolution;
            float[,] heights = data.GetHeights(0, 0, res, res);

            for (int i = 0; i < plainsCenters.Count; i++)
            {
                Vector3 center = plainsCenters[i];
                float radius = plainsRadii[i];

                for (int y = 0; y < res; y++)
                {
                    for (int x = 0; x < res; x++)
                    {
                        Vector3 worldPos = terrain.transform.position +
                            new Vector3(x * data.size.x / (res - 1), 0, y * data.size.z / (res - 1));
                        float dist = Vector2.Distance(new Vector2(worldPos.x, worldPos.z),
                                                      new Vector2(center.x, center.z));
                        if (dist > radius) continue;

                        float t = Mathf.Clamp01(dist / radius);
                        float falloff = Mathf.Pow(1f - t, plainsSmoothing);

                        // Add gentle noise for texture
                        float targetHeight = plainsNoiseStrength * Mathf.PerlinNoise(worldPos.x * 0.1f, worldPos.z * 0.1f);
                        float normalizedHeight = heights[y, x];

                        // Blend the terrain height toward the target plains height
                        heights[y, x] = Mathf.Lerp(normalizedHeight, targetHeight, plainsHeightOffset * falloff);
                    }
                }
            }

            data.SetHeights(0, 0, heights);
        }

        Debug.Log($"Plains Generation Complete: Attempted={numberOfPlainsPatches}, Successful={successful}, Relocated={relocated}, Merged={merged}, Failed={failed}");
    }


    private float GenerateNoise(float x, float y, float scale)
    {
        float amplitude = 1f;
        float frequency = 1f;
        float noiseHeight = 0f;
        float maxPossibleHeight = 0f;

        for (int i = 0; i < octaves; i++)
        {
            float perlin = Mathf.PerlinNoise(x * frequency / scale, y * frequency / scale);
            noiseHeight += perlin * amplitude;
            maxPossibleHeight += amplitude;

            amplitude *= persistence;
            frequency *= lacunarity;
        }

        return noiseHeight / maxPossibleHeight;
    }

    public Vector3 GetTerrainCenter()
    {
        if (terrains == null || terrains.Length == 0)
            return Vector3.zero;

        Vector3 center = Vector3.zero;
        int count = 0;
        foreach (var t in terrains)
        {
            if (t != null)
            {
                center += t.transform.position + new Vector3(terrainSize / 2f, 0, terrainSize / 2f);
                count++;
            }
        }
        if (count > 0) center /= count;
        return center;
    }

    public float GetHeightAtPoint(Vector3 worldPos)
    {
        foreach (Terrain terrain in terrains)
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

    public bool IsInsidePlains(Vector3 worldPos)
    {
        for (int i = 0; i < plainsCenters.Count; i++)
        {
            Vector2 pos2D = new Vector2(worldPos.x, worldPos.z);
            Vector2 center2D = new Vector2(plainsCenters[i].x, plainsCenters[i].z);
            if (Vector2.Distance(pos2D, center2D) <= plainsRadii[i])
                return true;
        }
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = GetTerrainCenter();

        // Playable area
        Gizmos.color = gizmoColor;
        Gizmos.DrawWireSphere(center, roughnessRadius);
        Gizmos.DrawWireSphere(center, roughnessRadius + edgeBlendDistance);

        // Plains spawn area
        Gizmos.color = new Color(0f, 0.5f, 1f, 0.3f);
        Gizmos.DrawWireSphere(center, minSpawnDistance);
        Gizmos.DrawWireSphere(center, maxSpawnDistance);

        // Plains patches
        if (plainsCenters != null)
        {
            Gizmos.color = plainsGizmoColor;
            for (int i = 0; i < plainsCenters.Count; i++)
            {
                Gizmos.DrawWireCube(plainsCenters[i], new Vector3(plainsRadii[i] * 2, 1, plainsRadii[i] * 2));
            }
        }
    }
}
