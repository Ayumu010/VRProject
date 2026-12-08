using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Per-TriggerSlotManager coordinator for two-hand Trion cube assembly.
/// The component is created lazily by the first Asteroid-family TriggerBehaviour.
/// </summary>
[DisallowMultipleComponent]
public sealed class CompositeAssemblyCoordinator : MonoBehaviour
{
    private sealed class Candidate
    {
        public Asteroid Owner;
        public AsteroidCubePiece Piece;
        public ProjectileProfile SourceProfile;
        public TriggerSide Side;
        public float ContactTime;
        public int LastLoggedSecond;
    }

    private static readonly string LibraryResourcePath = "CompositeProjectileLibrary";
    private readonly List<Candidate> candidates = new List<Candidate>(2);

    private CompositeProjectileLibrary library;
    private bool warnedMissingLibrary;

    public static CompositeAssemblyCoordinator GetOrCreate(TriggerSlotManager manager)
    {
        if (manager == null)
            return null;

        CompositeAssemblyCoordinator coordinator =
            manager.GetComponent<CompositeAssemblyCoordinator>();

        if (coordinator == null)
            coordinator = manager.gameObject.AddComponent<CompositeAssemblyCoordinator>();

        return coordinator;
    }

    private void Awake()
    {
        library = Resources.Load<CompositeProjectileLibrary>(LibraryResourcePath);
        if (library == null)
        {
            warnedMissingLibrary = true;
            Debug.LogError(
                "CompositeAssemblyCoordinator: Resources/CompositeProjectileLibrary.asset was not found.",
                this);
        }
    }

    public void RegisterCandidate(
        Asteroid owner,
        AsteroidCubePiece piece,
        TriggerSide side,
        ProjectileProfile sourceProfile)
    {
        if (owner == null || piece == null || sourceProfile == null || library == null)
            return;

        RemoveCandidate(owner);
        if (!owner.IsCompositeCandidate(piece))
            return;

        candidates.Add(new Candidate
        {
            Owner = owner,
            Piece = piece,
            SourceProfile = sourceProfile,
            Side = side,
            ContactTime = 0f,
            LastLoggedSecond = 0
        });

        Debug.Log(
            $"Composite assembly candidate registered: {sourceProfile.name} [{side}]",
            owner);
    }

    public void RemoveCandidate(Asteroid owner)
    {
        if (owner == null)
            return;

        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            if (candidates[i].Owner == owner)
                candidates.RemoveAt(i);
        }
    }

    private void Update()
    {
        if (library == null || candidates.Count < 2)
            return;

        for (int i = candidates.Count - 1; i >= 0; i--)
        {
            Candidate candidate = candidates[i];
            if (candidate.Owner == null ||
                candidate.Piece == null ||
                !candidate.Owner.IsCompositeCandidate(candidate.Piece))
            {
                candidates.RemoveAt(i);
            }
        }

        if (candidates.Count < 2)
            return;

        for (int i = 0; i < candidates.Count - 1; i++)
        {
            Candidate a = candidates[i];
            for (int j = i + 1; j < candidates.Count; j++)
            {
                Candidate b = candidates[j];

                if (a.Owner == b.Owner || a.Side == b.Side)
                    continue;

                if (!library.TryGetResult(a.SourceProfile, b.SourceProfile,
                        out CompositeProjectileProfile compositeProfile))
                {
                    continue;
                }

                float gap = CalculateBoundsGap(
                    a.Piece.WorldBounds,
                    b.Piece.WorldBounds);

                if (gap > library.ContactDistanceMeters)
                {
                    a.ContactTime = 0f;
                    b.ContactTime = 0f;
                    a.LastLoggedSecond = 0;
                    b.LastLoggedSecond = 0;
                    continue;
                }

                float elapsed = Mathf.Max(a.ContactTime, b.ContactTime) + Time.deltaTime;
                a.ContactTime = elapsed;
                b.ContactTime = elapsed;

                int elapsedSecond = Mathf.FloorToInt(elapsed);
                if (elapsedSecond > a.LastLoggedSecond &&
                    elapsedSecond % Mathf.Max(1, Mathf.RoundToInt(library.ProgressLogIntervalSeconds)) == 0)
                {
                    a.LastLoggedSecond = elapsedSecond;
                    b.LastLoggedSecond = elapsedSecond;
                    Debug.Log(
                        $"Composite assembly: {compositeProfile.name} / {elapsed:F0}/{library.CompositionTimeSeconds:F0}s",
                        a.Owner);
                }

                if (elapsed < library.CompositionTimeSeconds)
                    continue;

                // Remove before invoking callbacks so the same pair cannot complete twice.
                candidates.RemoveAt(j);
                candidates.RemoveAt(i);

                bool completed = a.Owner.CompleteCompositeAssembly(
                    b.Owner,
                    a.Piece,
                    b.Piece,
                    compositeProfile);

                if (completed)
                {
                    Debug.Log(
                        $"Composite projectile completed: {compositeProfile.name}",
                        a.Owner);
                }
                else
                {
                    Debug.LogWarning(
                        $"Composite assembly failed: {compositeProfile.name}",
                        a.Owner);
                }

                return;
            }
        }
    }

    private static float CalculateBoundsGap(Bounds a, Bounds b)
    {
        Vector3 centerDelta = new Vector3(
            Mathf.Abs(a.center.x - b.center.x),
            Mathf.Abs(a.center.y - b.center.y),
            Mathf.Abs(a.center.z - b.center.z));

        Vector3 overlap = centerDelta - a.extents - b.extents;
        Vector3 positiveGap = new Vector3(
            Mathf.Max(0f, overlap.x),
            Mathf.Max(0f, overlap.y),
            Mathf.Max(0f, overlap.z));

        return positiveGap.magnitude;
    }

    private void OnDestroy()
    {
        candidates.Clear();
    }
}
