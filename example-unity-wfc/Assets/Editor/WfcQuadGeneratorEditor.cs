using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WfcQuadGenerator))]
public class WfcQuadGeneratorEditor : Editor
{
    private enum PaintTile
    {
        Water,
        Sand,
        Grass,
        Mountain
    }

    private SerializedProperty examplePatternProperty;
    private SerializedProperty waterColorProperty;
    private SerializedProperty sandColorProperty;
    private SerializedProperty grassColorProperty;
    private SerializedProperty mountainColorProperty;

    private PaintTile selectedPaintTile = PaintTile.Grass;
    private char[,] patternGrid;
    private int patternWidth;
    private int patternHeight;
    private int resizeWidth;
    private int resizeHeight;
    private string cachedPatternText = string.Empty;
    private Vector2 painterScroll;

    private const int CellButtonSize = 24;
    private const int PainterMaxVisibleHeight = 280;

    private void OnEnable()
    {
        examplePatternProperty = serializedObject.FindProperty("examplePattern");
        waterColorProperty = serializedObject.FindProperty("waterColor");
        sandColorProperty = serializedObject.FindProperty("sandColor");
        grassColorProperty = serializedObject.FindProperty("grassColor");
        mountainColorProperty = serializedObject.FindProperty("mountainColor");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        DrawDefaultInspector();
        DrawPatternPainter();

        serializedObject.ApplyModifiedProperties();

        WfcQuadGenerator generator = (WfcQuadGenerator)target;

        GUILayout.Space(10);
        GUILayout.Label("WFC Controls", EditorStyles.boldLabel);

        if (GUILayout.Button("Generate WFC Grid"))
            generator.Generate();

        if (GUILayout.Button("Start Stepwise WFC (Play Mode)"))
            generator.StartStepwiseGeneration();

        if (GUILayout.Button("Stop Stepwise"))
            generator.StopStepwiseGeneration();

        if (GUILayout.Button("Print Learned Rules"))
            Debug.Log(generator.DescribeRules());

        if (GUILayout.Button("Clear Grid"))
            generator.ClearGrid();
    }

    private void DrawPatternPainter()
    {
        if (examplePatternProperty == null)
            return;

        EnsurePainterGridFromPattern();

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Example Pattern Painter", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Select a brush tile, then click or drag on the grid to paint. The painted grid is written into examplePattern.", MessageType.Info);

        DrawBrushToolbar();
        DrawResizeControls();
        DrawPainterGrid();

        if (GUILayout.Button("Normalize Pattern Text From Grid"))
            WriteGridToPatternProperty();
    }

    private void DrawBrushToolbar()
    {
        EditorGUILayout.LabelField("Paint Tool", EditorStyles.miniBoldLabel);
        EditorGUILayout.BeginHorizontal();
        DrawBrushToggle(PaintTile.Water, 'W', GetTileColor('W'));
        DrawBrushToggle(PaintTile.Sand, 'S', GetTileColor('S'));
        DrawBrushToggle(PaintTile.Grass, 'G', GetTileColor('G'));
        DrawBrushToggle(PaintTile.Mountain, 'M', GetTileColor('M'));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(2);
        EditorGUILayout.LabelField("W", GUILayout.Width(20));
        EditorGUILayout.LabelField("Water", GUILayout.Width(48));
        EditorGUILayout.LabelField("S", GUILayout.Width(20));
        EditorGUILayout.LabelField("Sand", GUILayout.Width(48));
        EditorGUILayout.LabelField("G", GUILayout.Width(20));
        EditorGUILayout.LabelField("Grass", GUILayout.Width(48));
        EditorGUILayout.LabelField("M", GUILayout.Width(20));
        EditorGUILayout.LabelField("Mountain", GUILayout.Width(70));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);
    }

    private void DrawBrushToggle(PaintTile tile, char labelChar, Color color)
    {
        bool isSelected = selectedPaintTile == tile;
        Color previousBg = GUI.backgroundColor;
        GUI.backgroundColor = isSelected ? Color.Lerp(color, Color.white, 0.2f) : color;

        if (GUILayout.Toggle(isSelected, labelChar.ToString(), "Button", GUILayout.Width(34), GUILayout.Height(24)))
            selectedPaintTile = tile;

        GUI.backgroundColor = previousBg;
    }

    private void DrawResizeControls()
    {
        resizeWidth = Mathf.Max(1, resizeWidth);
        resizeHeight = Mathf.Max(1, resizeHeight);

        EditorGUILayout.LabelField("Pattern Size", GUILayout.Width(72));

        resizeWidth = EditorGUILayout.IntField("W", resizeWidth);
        resizeHeight = EditorGUILayout.IntField("H", resizeHeight);

        resizeWidth = Mathf.Clamp(resizeWidth, 1, 128);
        resizeHeight = Mathf.Clamp(resizeHeight, 1, 128);

        if (GUILayout.Button("Resize", GUILayout.Width(70)))
            ResizePatternGrid(Mathf.Clamp(resizeWidth, 1, 128), Mathf.Clamp(resizeHeight, 1, 128));

        if (GUILayout.Button("Fill Brush", GUILayout.Width(80)))
            FillPatternGrid(GetBrushChar());

    }

    private void DrawPainterGrid()
    {
        if (patternGrid == null || patternWidth <= 0 || patternHeight <= 0)
            return;

        float rowWidth = patternWidth * (CellButtonSize + 2f) + 8f;
        float contentHeight = patternHeight * (CellButtonSize + 2f) + 8f;
        float viewportHeight = Mathf.Min(PainterMaxVisibleHeight, contentHeight + 8f);

        Rect viewport = GUILayoutUtility.GetRect(rowWidth + 18f, viewportHeight, GUILayout.ExpandWidth(true));
        Rect content = new Rect(0f, 0f, Mathf.Max(viewport.width - 16f, rowWidth), contentHeight);

        painterScroll = GUI.BeginScrollView(viewport, painterScroll, content);

        for (int y = 0; y < patternHeight; y++)
        {
            for (int x = 0; x < patternWidth; x++)
            {
                Rect cellRect = new Rect(4f + x * (CellButtonSize + 2f), 4f + y * (CellButtonSize + 2f), CellButtonSize, CellButtonSize);
                char tile = patternGrid[x, y];

                Color previousBg = GUI.backgroundColor;
                GUI.backgroundColor = GetTileColor(tile);

                bool pressed = GUI.RepeatButton(cellRect, tile.ToString());
                GUI.backgroundColor = previousBg;

                if (pressed)
                    PaintCell(x, y, GetBrushChar());
            }
        }

        GUI.EndScrollView();
    }

    private void PaintCell(int x, int y, char tile)
    {
        if (patternGrid == null)
            return;

        if (x < 0 || y < 0 || x >= patternWidth || y >= patternHeight)
            return;

        char normalized = NormalizeTileChar(tile);
        if (patternGrid[x, y] == normalized)
            return;

        Undo.RecordObject(target, "Paint WFC Example Tile");
        patternGrid[x, y] = normalized;
        WriteGridToPatternProperty();
        GUI.changed = true;
    }

    private void FillPatternGrid(char tile)
    {
        if (patternGrid == null)
            return;

        Undo.RecordObject(target, "Fill WFC Example Pattern");

        char normalized = NormalizeTileChar(tile);
        for (int y = 0; y < patternHeight; y++)
        {
            for (int x = 0; x < patternWidth; x++)
                patternGrid[x, y] = normalized;
        }

        WriteGridToPatternProperty();
    }

    private void ResizePatternGrid(int newWidth, int newHeight)
    {
        if (newWidth <= 0 || newHeight <= 0)
            return;

        Undo.RecordObject(target, "Resize WFC Example Pattern");

        char[,] oldGrid = patternGrid;
        int oldWidth = patternWidth;
        int oldHeight = patternHeight;

        patternWidth = newWidth;
        patternHeight = newHeight;
        patternGrid = new char[patternWidth, patternHeight];

        char fill = GetBrushChar();
        for (int y = 0; y < patternHeight; y++)
        {
            for (int x = 0; x < patternWidth; x++)
            {
                bool hasOld = oldGrid != null && x < oldWidth && y < oldHeight;
                patternGrid[x, y] = hasOld ? NormalizeTileChar(oldGrid[x, y]) : fill;
            }
        }

        resizeWidth = patternWidth;
        resizeHeight = patternHeight;
        WriteGridToPatternProperty();
    }

    private void EnsurePainterGridFromPattern()
    {
        if (examplePatternProperty == null)
            return;

        string currentPattern = examplePatternProperty.stringValue ?? string.Empty;
        if (patternGrid != null && currentPattern == cachedPatternText)
            return;

        string[] rows = currentPattern.Replace("\r", string.Empty).Split('\n');
        List<string> validRows = new List<string>();

        for (int i = 0; i < rows.Length; i++)
        {
            string cleaned = rows[i].Replace(" ", string.Empty).Trim();
            if (!string.IsNullOrEmpty(cleaned))
                validRows.Add(cleaned);
        }

        if (validRows.Count == 0)
            validRows.Add("GGGG");

        int width = 1;
        for (int i = 0; i < validRows.Count; i++)
            width = Mathf.Max(width, validRows[i].Length);

        patternWidth = Mathf.Clamp(width, 1, 128);
        patternHeight = Mathf.Clamp(validRows.Count, 1, 128);
        patternGrid = new char[patternWidth, patternHeight];

        for (int y = 0; y < patternHeight; y++)
        {
            string row = validRows[y];
            for (int x = 0; x < patternWidth; x++)
            {
                char c = x < row.Length ? row[x] : 'G';
                patternGrid[x, y] = NormalizeTileChar(c);
            }
        }

        resizeWidth = patternWidth;
        resizeHeight = patternHeight;
        cachedPatternText = BuildPatternTextFromGrid();

        if (currentPattern != cachedPatternText)
            examplePatternProperty.stringValue = cachedPatternText;
    }

    private void WriteGridToPatternProperty()
    {
        if (examplePatternProperty == null || patternGrid == null)
            return;

        cachedPatternText = BuildPatternTextFromGrid();
        examplePatternProperty.stringValue = cachedPatternText;
        serializedObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(target);
    }

    private string BuildPatternTextFromGrid()
    {
        if (patternGrid == null || patternWidth <= 0 || patternHeight <= 0)
            return string.Empty;

        StringBuilder builder = new StringBuilder(patternWidth * patternHeight + patternHeight - 1);
        for (int y = 0; y < patternHeight; y++)
        {
            for (int x = 0; x < patternWidth; x++)
                builder.Append(NormalizeTileChar(patternGrid[x, y]));

            if (y < patternHeight - 1)
                builder.Append('\n');
        }

        return builder.ToString();
    }

    private char GetBrushChar()
    {
        switch (selectedPaintTile)
        {
            case PaintTile.Water:
                return 'W';
            case PaintTile.Sand:
                return 'S';
            case PaintTile.Grass:
                return 'G';
            case PaintTile.Mountain:
                return 'M';
            default:
                return 'G';
        }
    }

    private static char NormalizeTileChar(char tile)
    {
        switch (char.ToUpperInvariant(tile))
        {
            case 'W':
                return 'W';
            case 'S':
                return 'S';
            case 'G':
                return 'G';
            case 'M':
                return 'M';
            default:
                return 'G';
        }
    }

    private Color GetTileColor(char tile)
    {
        switch (NormalizeTileChar(tile))
        {
            case 'W':
                return waterColorProperty != null ? waterColorProperty.colorValue : new Color(0.15f, 0.45f, 0.9f);
            case 'S':
                return sandColorProperty != null ? sandColorProperty.colorValue : new Color(0.93f, 0.83f, 0.57f);
            case 'G':
                return grassColorProperty != null ? grassColorProperty.colorValue : new Color(0.2f, 0.7f, 0.25f);
            case 'M':
                return mountainColorProperty != null ? mountainColorProperty.colorValue : new Color(0.55f, 0.55f, 0.55f);
            default:
                return Color.magenta;
        }
    }
}
