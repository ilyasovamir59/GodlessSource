using UnityEngine;

/// <summary>
/// Сохранённая поза модели героя (например, на коленях у ручья), снятая прямо со сцены:
/// Tools ▸ Story ▸ Capture Hero Kneel Pose. Сборщик Акта I берёт её вместо собственной позы,
/// поэтому пересборка сцены позу не затирает. Положение корня — относительно объекта Stream.
/// </summary>
public class HeroPoseData : ScriptableObject
{
    public string[] boneNames = new string[0];
    public Quaternion[] rotations = new Quaternion[0];
    public Vector3[] positions = new Vector3[0];
    [Tooltip("Root position and rotation in the space of the parent (Stream)")]
    public Vector3 rootLocalPosition;
    public Quaternion rootLocalRotation = Quaternion.identity;
}
