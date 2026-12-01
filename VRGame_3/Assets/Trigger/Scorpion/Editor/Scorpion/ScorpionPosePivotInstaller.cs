#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inserts an identity PosePivot below each Scorpion weapon wrapper prefab.
/// Existing direct children are reparented with local transforms preserved.
/// This is an explicit, idempotent editor command; it never runs automatically.
/// </summary>
public static class ScorpionPosePivotInstaller
{
    private const string PosePivotName = "PosePivot";

    private static readonly string[] WeaponPrefabPaths =
    {
        "Assets/Trigger/Scorpion/Model/Scorpion.prefab",
        "Assets/Trigger/Scorpion/Model/ThrowScorpion.prefab",
        "Assets/Trigger/Scorpion/Model/BranchBlade.prefab"
    };

    [MenuItem("Tools/Scorpion/Pose Setup/Insert PosePivot Into Weapon Prefabs")]
    private static void InsertPosePivots()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog(
                "Scorpion Pose Setup",
                "Play Mode中は実行できません。Play Modeを終了してから実行してください。",
                "OK");
            return;
        }

        bool confirmed = EditorUtility.DisplayDialog(
            "Scorpion Pose Setup",
            "次の3つのPrefabへ、位置・角度調整用のPosePivotを追加します。\n\n" +
            "・Scorpion.prefab（通常刃）\n" +
            "・ThrowScorpion.prefab（投擲刃）\n" +
            "・BranchBlade.prefab（枝刃）\n\n" +
            "既存の子TransformのLocal Position / Rotation / Scaleは維持します。\n" +
            "実行前に3つのPrefabをバックアップしてください。",
            "実行する",
            "キャンセル");

        if (!confirmed)
            return;

        int changedCount = 0;
        int skippedCount = 0;
        List<string> errors = new List<string>();

        foreach (string path in WeaponPrefabPaths)
        {
            try
            {
                InstallForPrefab(path, out bool changed);
                if (changed)
                    changedCount++;
                else
                    skippedCount++;
            }
            catch (Exception exception)
            {
                errors.Add(path + "\n" + exception.Message);
                Debug.LogException(exception);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string summary =
            $"PosePivot設定が完了しました。\n変更: {changedCount}件\n変更不要: {skippedCount}件";

        if (errors.Count > 0)
        {
            summary += "\n\nエラー: " + errors.Count + "件\n" + string.Join("\n\n", errors);
            EditorUtility.DisplayDialog("Scorpion Pose Setup（要確認）", summary, "OK");
            Debug.LogError(summary);
        }
        else
        {
            EditorUtility.DisplayDialog("Scorpion Pose Setup", summary, "OK");
            Debug.Log(summary);
        }
    }

    [MenuItem("Tools/Scorpion/Pose Setup/Check PosePivot Setup")]
    private static void CheckPosePivots()
    {
        List<string> missing = new List<string>();

        foreach (string path in WeaponPrefabPaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                missing.Add(path + "（Prefabが見つかりません）");
                continue;
            }

            Transform pivot = prefab.transform.Find(PosePivotName);
            if (pivot == null || pivot.childCount == 0)
                missing.Add(path + "（PosePivot未設定、または中身が空です）");
        }

        if (missing.Count == 0)
        {
            EditorUtility.DisplayDialog(
                "Scorpion Pose Setup",
                "通常刃・投擲刃・枝刃の3つすべてにPosePivotが設定されています。",
                "OK");
        }
        else
        {
            EditorUtility.DisplayDialog(
                "Scorpion Pose Setup",
                "次のPrefabにPosePivotがありません。\n\n" + string.Join("\n", missing),
                "OK");
        }
    }

    private static void InstallForPrefab(string path, out bool changed)
    {
        changed = false;

        GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefabAsset == null)
            throw new InvalidOperationException("Prefabが見つかりません。");

        GameObject contents = PrefabUtility.LoadPrefabContents(path);
        if (contents == null)
            throw new InvalidOperationException("Prefab contentsをロードできませんでした。");

        try
        {
            Transform root = contents.transform;
            Transform pivot = root.Find(PosePivotName);

            List<Transform> childrenToMove = new List<Transform>();
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child != pivot)
                    childrenToMove.Add(child);
            }

            if (pivot == null && childrenToMove.Count == 0)
                throw new InvalidOperationException("PosePivotへ移動するモデル子オブジェクトがありません。");

            if (pivot == null)
            {
                GameObject pivotObject = new GameObject(PosePivotName);
                pivot = pivotObject.transform;
                pivot.SetParent(root, false);
                pivot.localPosition = Vector3.zero;
                pivot.localRotation = Quaternion.identity;
                pivot.localScale = Vector3.one;
            }

            if (childrenToMove.Count == 0)
                return;

            // PosePivotはIdentityに固定し、モデル側の既存Local Transformをそのまま移す。
            // SetParent(false)により、既存Prefabのモデル配置・スケールは変化しない。
            for (int i = 0; i < childrenToMove.Count; i++)
                childrenToMove[i].SetParent(pivot, false);

            PrefabUtility.SaveAsPrefabAsset(contents, path, out bool success);
            if (!success)
                throw new InvalidOperationException("Prefabの保存に失敗しました。");

            changed = true;
            Debug.Log($"Scorpion Pose Setup: PosePivotを追加しました。 {path}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }
}
#endif
