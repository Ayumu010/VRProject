#if UNITY_EDITOR

using UnityEditor;
using UnityEngine;

/// <summary>
/// 弧月のGripAttachを簡単に調整するためのEditor拡張。
///
/// ・Inspectorからローカル位置を調整
/// ・Inspectorからローカル回転を調整
/// ・SceneViewから直接移動・回転
/// ・Prefab Modeでの編集に対応
///
/// 剣本体のTransformやScaleは変更しない。
/// </summary>
[CustomEditor(typeof(KogetsuWeapon))]
public sealed class KogetsuWeaponEditor : Editor
{
    private bool editGripAttachInScene;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // 既存のInspector項目を維持する。
        DrawPropertiesExcluding(
            serializedObject,
            "m_Script");

        serializedObject.ApplyModifiedProperties();

        KogetsuWeapon weapon =
            target as KogetsuWeapon;

        if (weapon == null)
            return;

        Transform gripAttach =
            GetGripAttachTransform(weapon);

        EditorGUILayout.Space(12);

        EditorGUILayout.LabelField(
            "Grip Attach Calibration",
            EditorStyles.boldLabel);

        if (gripAttach == null)
        {
            EditorGUILayout.HelpBox(
                "GripAttachが設定されていません。",
                MessageType.Error);

            return;
        }

        EditorGUILayout.HelpBox(
            "GripAttachはVRコントローラーと剣の位置・回転を合わせる基準です。\n" +
            "剣本体やVisualRootではなく、このTransformだけを調整してください。",
            MessageType.Info);

        EditorGUILayout.Space(5);

        // ローカル位置・回転
        Vector3 localPosition =
            gripAttach.localPosition;

        Vector3 localEulerAngles =
            gripAttach.localEulerAngles;

        EditorGUI.BeginChangeCheck();

        localPosition =
            EditorGUILayout.Vector3Field(
                "Local Position",
                localPosition);

        localEulerAngles =
            EditorGUILayout.Vector3Field(
                "Local Rotation",
                localEulerAngles);

        if (EditorGUI.EndChangeCheck())
        {
            ApplyLocalPose(
                gripAttach,
                localPosition,
                localEulerAngles);
        }

        EditorGUILayout.Space(8);

        // SceneView編集
        bool newEditMode =
            EditorGUILayout.ToggleLeft(
                "Scene Viewで直接編集",
                editGripAttachInScene);

        if (newEditMode != editGripAttachInScene)
        {
            editGripAttachInScene = newEditMode;
            SceneView.RepaintAll();
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("GripAttachにフォーカス"))
            {
                FocusGripAttach(gripAttach);
            }

            if (GUILayout.Button("変更内容を反映"))
            {
                EditorUtility.SetDirty(gripAttach);

                PrefabUtility
                    .RecordPrefabInstancePropertyModifications(
                        gripAttach);

                AssetDatabase.SaveAssets();
            }
        }

        EditorGUILayout.Space(5);

        EditorGUILayout.HelpBox(
            "赤：ローカルX軸\n" +
            "緑：ローカルY軸\n" +
            "青：ローカルZ軸（Forward）\n\n" +
            "Scene View編集を有効にすると、位置・回転ハンドルで調整できます。",
            MessageType.None);
    }

    /// <summary>
    /// 現在設定されているGripAttachを取得する。
    /// </summary>
    private static Transform GetGripAttachTransform(
        KogetsuWeapon weapon)
    {
        SerializedObject serializedWeapon =
            new SerializedObject(weapon);

        SerializedProperty property =
            serializedWeapon.FindProperty(
                "gripAttachTransform");

        Transform gripAttach =
            property != null
                ? property.objectReferenceValue as Transform
                : null;

        return gripAttach != null
            ? gripAttach
            : weapon.GripAttachTransform;
    }

    /// <summary>
    /// Inspectorからローカル位置・回転を変更する。
    /// </summary>
    private static void ApplyLocalPose(
        Transform gripAttach,
        Vector3 localPosition,
        Vector3 localEulerAngles)
    {
        if (gripAttach == null)
            return;

        Undo.RecordObject(
            gripAttach,
            "Calibrate Kogetsu Grip Attach");

        gripAttach.localPosition =
            localPosition;

        gripAttach.localRotation =
            Quaternion.Euler(localEulerAngles);

        SaveTransform(gripAttach);
    }

    /// <summary>
    /// 変更をPrefab・Sceneへ反映する。
    /// </summary>
    private static void SaveTransform(
        Transform targetTransform)
    {
        EditorUtility.SetDirty(targetTransform);

        PrefabUtility
            .RecordPrefabInstancePropertyModifications(
                targetTransform);
    }

    /// <summary>
    /// SceneViewをGripAttachの位置に合わせる。
    /// </summary>
    private static void FocusGripAttach(
        Transform gripAttach)
    {
        if (gripAttach == null)
            return;

        EditorGUIUtility.PingObject(
            gripAttach.gameObject);

        SceneView view =
            SceneView.lastActiveSceneView;

        if (view != null)
        {
            view.Frame(
                new Bounds(
                    gripAttach.position,
                    Vector3.one * 0.15f),
                false);
        }
    }

    /// <summary>
    /// SceneViewでの直接編集。
    /// </summary>
    private void OnSceneGUI()
    {
        if (!editGripAttachInScene)
            return;

        KogetsuWeapon weapon =
            target as KogetsuWeapon;

        if (weapon == null)
            return;

        Transform gripAttach =
            GetGripAttachTransform(weapon);

        if (gripAttach == null)
            return;

        Vector3 position =
            gripAttach.position;

        Quaternion rotation =
            gripAttach.rotation;

        // 座標軸の表示
        float axisLength =
            HandleUtility.GetHandleSize(position) * 0.25f;

        Color previousColor =
            Handles.color;

        Handles.color = Color.red;

        Handles.DrawLine(
            position,
            position + gripAttach.right * axisLength);

        Handles.color = Color.green;

        Handles.DrawLine(
            position,
            position + gripAttach.up * axisLength);

        Handles.color = Color.blue;

        Handles.DrawLine(
            position,
            position + gripAttach.forward * axisLength);

        Handles.Label(
            position + gripAttach.forward * axisLength,
            "GripAttach (+Z)");

        Handles.color = previousColor;

        // 位置・回転ハンドル
        EditorGUI.BeginChangeCheck();

        Vector3 newPosition =
            Handles.PositionHandle(
                position,
                rotation);

        Quaternion newRotation =
            Handles.RotationHandle(
                rotation,
                position);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(
                gripAttach,
                "Move Kogetsu Grip Attach");

            gripAttach.SetPositionAndRotation(
                newPosition,
                newRotation);

            SaveTransform(gripAttach);
        }
    }
}

#endif