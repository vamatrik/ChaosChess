using System;
using DisplayKit.Elements;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using UnityEngine.UIElements;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

// Each physical piece travels between squares. Redraw its layers only on promotion or replay.
internal sealed class Piece
{
    private readonly DisplayElement root;
    private readonly DisplayElement[] layers = new DisplayElement[14];
    public int Code { get; private set; }
    public int Square { get; private set; } = -1;
    public bool Used;
    private int count;
    private float duration;
    private float left, top, startX, startY, targetX, targetY, progress = 1;

    private readonly DisplayElement[] outlines;

    public Piece(DisplayElement board, bool miniature = false)
    {
        root = Box(board, 0, 0, 12.5f, 12.5f, Color.clear);
        // Place every silhouette behind every fill to avoid seams at joints.
        outlines = miniature ? Array.Empty<DisplayElement>() : new DisplayElement[11];
        for (int i = 0; i < outlines.Length; i++)
            outlines[i] = Box(root, 0, 0, 0, 0, Color.clear);
        for (int i = 0; i < layers.Length; i++)
            layers[i] = Box(root, 0, 0, 0, 0, Color.clear);
    }

    public static void Miniature(DisplayElement parent, int code)
    {
        var piece = new Piece(parent, true);
        SetRect(piece.root,0,0,100,100);
        piece.Paint(code);
    }

    public void Place(int code, int square, int index, bool glide, bool castle=false)
    {
        Used = true;
        if (Square == -1) SetVisible(root, true);
        if (code != Code) Paint(code);
        int old = Square;
        Square = square;
        float x = index % 8 * 12.5f, y = index / 8 * 12.5f;
        // Renders caused by selection or a language change must not interrupt a slide.
        if (progress < 1 && old==square && x==targetX && y==targetY) return;
        if (glide)
        {
            startX = left; startY = top;
            targetX = x; targetY = y;
            float distance = Math.Max(Math.Abs(targetX-startX),Math.Abs(targetY-startY))/12.5f;
            duration = Mathf.Clamp(.111f+.022f*distance,.12f,.215f);
            if (castle)
                duration = .155f;
            progress = 0;
        }
        else if (left != x || top != y || progress < 1)
        {
            progress = 1;
            SetPos(root, left = x, top = y);
        }
    }

    public void Hide()
    {
        if (Square < 0) return;
        Square = -1;
        progress = 1;
        SetVisible(root, false);
    }

    public void Tick(float dt)
    {
        if (progress >= 1) return;
        progress = Mathf.Min(1, progress + dt / duration);
        float t = progress * progress * (3 - 2*progress);
        SetPos(root, left = Mathf.Lerp(startX, targetX, t), top = Mathf.Lerp(startY, targetY, t));
    }

    private static void DrawLayer(DisplayElement layer, Color color, float x, float y, float w, float h, float radius = 0, float angle = 0)
    {
        SetVisible(layer, true);
        SetRect(layer, x, y, w, h);
        layer.Background.Color = color;
        layer.WithBorderRadius(radius);
        layer.Rotate(new Angle(angle, AngleUnit.Degree));
    }

    private void Paint(int code)
    {
        Code = code;
        count = 0;
        int kind = Math.Abs(code);
        Color ink = new(.055f, .103f, .146f);
        Color face = code > 0 ? new Color(1f, .976f, .873f) : ink;
        Color rim = code > 0 ? new Color(.56f, .43f, .28f) : new Color(.028f, .05f, .08f);
        Color edge = code > 0 ? new Color(.87f, .75f, .55f) : new Color(.24f, .34f, .39f);
        Color jewel = code > 0 ? ink : new Color(.98f, .78f, .44f);
        Color contour = code > 0 ? ink : new Color(.94f,.93f,.81f);
        int strokes = 0;
        void Part(Color color, float x, float y, float w, float h, float radius = 0, float angle = 0)
        {
            if (outlines.Length > 0 && (color == face || color == rim))
            {
                float pad = code > 0 ? 2.45f : 1.65f;
                DrawLayer(outlines[strokes++], contour, x-pad, y-pad, w+2*pad, h+2*pad, radius+pad, angle);
            }
            DrawLayer(layers[count++], color, x, y, w, h, radius, angle);
        }

        bool pawn = kind == 1;
        Part(new Color(.01f,.04f,.07f,.23f), 18, 83, 66, 10, 30);
        Part(rim, pawn ? 36 : 32, 43, pawn ? 28 : 36, 34, 8);
        Part(face, pawn ? 37 : 33, 40, pawn ? 26 : 34, 34, 8);
        Part(edge, pawn ? 39 : 35, 54, 4, 17, 3, 5);
        switch (kind)
        {
            case 1:
                Part(rim, 30, 21, 40, 39, 50);
                Part(face, 31, 19, 38, 38, 50);
                Part(edge, 37, 25, 10, 7, 8, -35);
                Part(rim, 31, 54, 38, 7, 6);
                Part(face, 30, 51, 40, 7, 6);
                break;
            case 2:
                Part(rim, 37, 21, 37, 54, 16, -14);
                Part(face, 36, 19, 36, 54, 16, -14);
                Part(face, 43, 12, 12, 22, 3, -18);
                Part(face, 19, 29, 42, 22, 7, -39);
                Part(jewel, 39, 29, 6, 6, 9);
                Part(edge, 60, 25, 5, 33, 5, -16);
                Part(jewel, 23, 45, 4, 4, 5);
                break;
            case 3:
                Part(rim, 31, 21, 38, 38, 10, 45);
                Part(face, 32, 18, 36, 36, 10, 45);
                Part(face, 44, 8, 12, 12, 9);
                Part(jewel, 51, 21, 5, 21, 4, 33);
                Part(rim, 27, 53, 46, 8, 5);
                Part(face, 27, 50, 46, 7, 5);
                break;
            case 4:
                Part(rim, 25, 31, 50, 18, 4);
                Part(face, 25, 29, 50, 17, 4);
                for (int x = 25; x < 75; x += 19) Part(face, x, 15, 12, 19, 2);
                Part(edge, 29, 38, 42, 4, 2);
                break;
            case 5:
                Part(face, 25, 21, 14, 33, 6, -21);
                Part(face, 61, 21, 14, 33, 6, 21);
                Part(face, 40, 18, 20, 33, 8);
                Part(face, 16, 15, 13, 13, 12);
                Part(face, 71, 15, 13, 13, 12);
                Part(face, 43, 6, 14, 14, 12);
                Part(jewel, 30, 49, 40, 5, 3);
                break;
            case 6:
                Part(face, 45, 5, 10, 30, 2);
                Part(face, 36, 12, 28, 8, 2);
                Part(face, 24, 28, 32, 28, 12, 26);
                Part(face, 44, 28, 32, 28, 12, -26);
                Part(jewel, 46, 34, 8, 8, 1, 45);
                Part(edge, 29, 51, 42, 5, 4);
                break;
        }
        Part(face, pawn ? 28 : 23, 68, pawn ? 44 : 54, 13, 8);
        Part(rim, pawn ? 24 : 18, 77, pawn ? 52 : 64, 12, 5);
        Part(face, pawn ? 24 : 18, 75, pawn ? 52 : 64, 10, 5);
        while (strokes < outlines.Length) SetVisible(outlines[strokes++], false);
        while (count < layers.Length) SetVisible(layers[count++], false);
    }
}
