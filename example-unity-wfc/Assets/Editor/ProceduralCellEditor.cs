using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ProceduralCell))]
public class ProceduralCellEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        GUILayout.Space(10);

        if (GUILayout.Button("Generate Cell"))
        {
            Generate((ProceduralCell)target);
        }

        if (GUILayout.Button("Clear Cell"))
        {
            Clear((ProceduralCell)target);
        }
    }

    static void Generate(ProceduralCell cell)
    {
        Clear(cell);

        CreateFloor(cell);

        cell.northWall = CreateWall(
            cell,
            "North Wall",
            new Vector3(0, cell.wallHeight * 0.5f, cell.floorLength * 0.5f),
            new Vector3(
                cell.floorWidth + cell.wallThickness,
                cell.wallHeight,
                cell.wallThickness));

        cell.southWall = CreateWall(
            cell,
            "South Wall",
            new Vector3(0, cell.wallHeight * 0.5f, -cell.floorLength * 0.5f),
            new Vector3(
                cell.floorWidth + cell.wallThickness,
                cell.wallHeight,
                cell.wallThickness));

        cell.eastWall = CreateWall(
            cell,
            "East Wall",
            new Vector3(cell.floorWidth * 0.5f, cell.wallHeight * 0.5f, 0),
            new Vector3(
                cell.wallThickness,
                cell.wallHeight,
                cell.floorLength + cell.wallThickness));

        cell.westWall = CreateWall(
            cell,
            "West Wall",
            new Vector3(-cell.floorWidth * 0.5f, cell.wallHeight * 0.5f, 0),
            new Vector3(
                cell.wallThickness,
                cell.wallHeight,
                cell.floorLength + cell.wallThickness));

        EditorUtility.SetDirty(cell);
    }

    static void CreateFloor(ProceduralCell cell)
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Quad);

        floor.name = "Floor";
        floor.transform.SetParent(cell.transform, false);

        floor.transform.localRotation = Quaternion.Euler(90, 0, 0);
        floor.transform.localScale = new Vector3(
            cell.floorWidth,
            cell.floorLength,
            1);

        if (cell.floorMaterial)
            floor.GetComponent<MeshRenderer>().sharedMaterial =
                cell.floorMaterial;

        cell.floor = floor.transform;
    }

    static Transform CreateWall(
        ProceduralCell cell,
        string name,
        Vector3 position,
        Vector3 scale)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);

        wall.name = name;
        wall.transform.SetParent(cell.transform, false);

        wall.transform.localPosition = position;
        wall.transform.localScale = scale;

        if (cell.wallMaterial)
            wall.GetComponent<MeshRenderer>().sharedMaterial =
                cell.wallMaterial;

        return wall.transform;
    }

    static void Clear(ProceduralCell cell)
    {
        while (cell.transform.childCount > 0)
        {
            DestroyImmediate(
                cell.transform.GetChild(0).gameObject);
        }

        cell.floor = null;
        cell.northWall = null;
        cell.southWall = null;
        cell.eastWall = null;
        cell.westWall = null;
    }
}