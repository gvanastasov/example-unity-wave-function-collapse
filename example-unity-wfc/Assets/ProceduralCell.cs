using UnityEngine;

public class ProceduralCell : MonoBehaviour
{
    [Header("Floor")]
    public float floorWidth = 4f;
    public float floorLength = 4f;

    [Header("Walls")]
    public float wallHeight = 2.5f;
    public float wallThickness = 0.2f;

    [Header("Materials")]
    public Material floorMaterial;
    public Material wallMaterial;

    [HideInInspector] public Transform floor;

    [HideInInspector] public Transform northWall;
    [HideInInspector] public Transform southWall;
    [HideInInspector] public Transform eastWall;
    [HideInInspector] public Transform westWall;
}