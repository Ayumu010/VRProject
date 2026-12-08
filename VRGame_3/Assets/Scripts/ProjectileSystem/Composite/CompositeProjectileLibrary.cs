using System;
using UnityEngine;

/// <summary>
/// Defines which two source projectile profiles can be assembled into a named composite shot.
/// Composition time and contact tolerance are shared by all recipes in this library.
/// </summary>
[CreateAssetMenu(
    fileName = "CompositeProjectileLibrary",
    menuName = "Game/Projectiles/Composite Projectile Library")]
public sealed class CompositeProjectileLibrary : ScriptableObject
{
    [Serializable]
    private sealed class Recipe
    {
        [SerializeField] private ProjectileProfile sourceA;
        [SerializeField] private ProjectileProfile sourceB;
        [SerializeField] private CompositeProjectileProfile result;

        public bool Matches(ProjectileProfile a, ProjectileProfile b)
        {
            return result != null &&
                   ((sourceA == a && sourceB == b) ||
                    (sourceA == b && sourceB == a));
        }

        public CompositeProjectileProfile Result => result;
    }

    [Header("Assembly Timing")]
    [SerializeField, Min(0.1f)]
    [Tooltip("Two confirmed, unsplit Trion cubes must remain touching for this many seconds.")]
    private float compositionTimeSeconds = 6f;

    [SerializeField, Min(0f)]
    [Tooltip("Maximum world-space gap between the two cube bounds while assembling.")]
    private float contactDistanceMeters = 0.06f;

    [SerializeField, Min(0.1f)]
    private float progressLogIntervalSeconds = 1f;

    [Header("Canon Recipes")]
    [SerializeField] private Recipe[] recipes = Array.Empty<Recipe>();

    public float CompositionTimeSeconds => Mathf.Max(0.1f, compositionTimeSeconds);
    public float ContactDistanceMeters => Mathf.Max(0f, contactDistanceMeters);
    public float ProgressLogIntervalSeconds => Mathf.Max(0.1f, progressLogIntervalSeconds);

    public bool TryGetResult(
        ProjectileProfile sourceA,
        ProjectileProfile sourceB,
        out CompositeProjectileProfile result)
    {
        result = null;
        if (sourceA == null || sourceB == null || recipes == null)
            return false;

        for (int i = 0; i < recipes.Length; i++)
        {
            Recipe recipe = recipes[i];
            if (recipe == null || !recipe.Matches(sourceA, sourceB))
                continue;

            result = recipe.Result;
            return result != null;
        }

        return false;
    }

    private void OnValidate()
    {
        compositionTimeSeconds = Mathf.Max(0.1f, compositionTimeSeconds);
        contactDistanceMeters = Mathf.Max(0f, contactDistanceMeters);
        progressLogIntervalSeconds = Mathf.Max(0.1f, progressLogIntervalSeconds);
    }
}
