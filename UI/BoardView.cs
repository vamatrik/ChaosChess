using System;
using System.Collections.Generic;
using ChaosChess.Chess;
using DisplayKit.Elements;
using DisplayKit.Enums;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed class BoardView
{
    internal readonly float X,Y,W,H;
    private readonly DisplayElement badge, star;
    private readonly DisplayText symbol;
    private static readonly Color Light = new(.94f,.95f,.867f), Dark = new(.455f,.616f,.411f);
    private static readonly Color Gold = new(1f,.77f,.35f);
    private readonly DisplayElement[] tiles = new DisplayElement[64];
    private readonly bool[] marked = new bool[64];
    private readonly DisplayElement[] marks = new DisplayElement[64];
    private readonly DisplayText[] files = new DisplayText[8], ranks = new DisplayText[8];
    private readonly Piece[] pieces = new Piece[32];
    private readonly DisplayElement hover;
    private bool flipped, labeled;
    private int hovered = -1;
    private int previousPly = -1, previousFrom = -1, previousTo = -1;
    private readonly DisplayElement scale, whiteFill;
    private bool scaleVisible, scaleFlipped;
    private float share = 50, goal = 50, origin = 50, elapsed = 1;

    public BoardView(DisplayElement root, float aspect = 16f/9)
    {
        W = Mathf.Min(aspect < 1.65f ? 48 : 45,80/aspect);
        H = W*aspect;
        X = 28.5f-W/2;
        Y = (100-H)/2;
        Box(root, X-.32f,Y-.57f,W+.64f,H+1.14f,new Color(.08f,.18f,.19f)).WithBorderRadius(6);
        var board = Box(root, X,Y,W,H,Dark);
        for (int i = 0; i < 64; i++)
        {
            tiles[i] = Box(board, i%8*12.5f, i/8*12.5f,12.54f,12.54f,Light);
            marks[i] = Box(tiles[i],37,37,26,26,new Color(.02f,.14f,.15f,.46f));
            marks[i].WithBorderRadius(100);
            SetVisible(marks[i],false);
        }
        for (int i = 0; i < 8; i++)
        {
            files[i] = Label(root,X+i*W/8,Y+H+.6f,W/8,3.8f,"",Light,21,TextAnchor.MiddleCenter,FontType.RobotoMonoMedium);
            ranks[i] = Label(root,X-2.7f,Y+i*H/8,2.1f,H/8,"",Light,21,TextAnchor.MiddleCenter,FontType.RobotoMonoMedium);
        }
        for (int i = 0; i < pieces.Length; i++) pieces[i] = new Piece(board);
        hover = Box(board,0,0,12.5f,12.5f,Color.clear);
        hover.WithBorder(3,Gold);
        SetVisible(hover,false);
        badge = Box(board,0,0,5,5,Dark);
        badge.WithBorderRadius(100).WithBorder(1.5f,Color.white);
        symbol = Label(badge,0,-1,100,100,"",Color.white,aspect < 1.65f ? 24 : 20,TextAnchor.MiddleCenter,FontType.RobotoBold);
        // Draw a star from strokes so a missing font glyph cannot produce a square.
        star = Box(badge,0,0,100,100,Color.clear);
        for (int i=0;i<5;i++)
        {
            var spoke = Box(star,44,12,12,76,Color.clear);
            spoke.Rotate(new UnityEngine.UIElements.Angle(i*72,UnityEngine.UIElements.AngleUnit.Degree));
            Box(spoke,0,0,100,56,Color.white).WithBorderRadius(4);
        }
        SetVisible(badge,false);

        // Stay outside the rank labels even on a 4:3 viewport.
        scale = Box(root,X-4.14f,Y,1.43f,H,new Color(.105f,.15f,.18f));
        scale.WithBorder(1.5f,new Color(.34f,.45f,.46f)).WithBorderRadius(5);
        whiteFill = Box(scale,0,50,100,50,new Color(.97f,.95f,.86f));
        whiteFill.WithBorderRadius(3);
        for (int i=1;i<8;i++)
        {
            bool middle = i==4;
            Box(scale,0,i*12.5f-.16f,middle ? 100 : 28,middle ? .36f : .22f,
                middle ? new Color(.86f,.57f,.19f) : new Color(.43f,.55f,.55f));
        }
        SetVisible(scale,false);
    }

    public void SetEvaluation(int? centipawns, bool flip)
    {
        if (centipawns == null)
        {
            if (scaleVisible) SetVisible(scale,false);
            scaleVisible = false;
            return;
        }
        int cp = centipawns.Value;
        float next = Math.Abs(cp) >= 29000 ? (cp > 0 ? 100 : 0)
            : 50f + 48f*(float)Math.Tanh(cp/400d);
        if (!scaleVisible || flip != scaleFlipped)
        {
            scaleFlipped = flip;
            SetVisible(scale,true);
            if (!scaleVisible) share = goal = 50;
            scaleVisible = true;
            PaintScale();
        }
        if (next == goal) return;
        origin = share;
        goal = next;
        elapsed = 0;
    }

    private void PaintScale() => SetRect(whiteFill,0,scaleFlipped ? 0 : 100-share,100,share);

    private int Map(int index) => index ^ (flipped ? 7 : 56);

    public int Point(float x, float y, bool enabled)
    {
        int index = enabled && x >= X && x < X+W && y >= Y && y < Y+H
            ? (int)((y-Y)*8/H)*8 + (int)((x-X)*8/W) : -1;
        if (index != hovered)
        {
            hovered = index;
            SetVisible(hover,index >= 0);
            if (index >= 0) SetPos(hover,index%8*12.5f,index/8*12.5f);
        }
        return index < 0 ? -1 : Map(index);
    }

    public void Show(ChessBoard b, bool flip, int selected, List<ChessMove> legal, bool animate, string pending = null, AnalyzedPly annotation = null)
    {
        int ply = b.UciHistory.Count;
        bool adjacent = animate && flipped == flip && previousPly >= 0 && Math.Abs(ply-previousPly)==1;
        bool reverse = previousPly > ply;
        int from = reverse ? previousTo : b.LastMoveFrom;
        int to = reverse ? previousFrom : b.LastMoveTo;
        previousPly = ply;
        previousFrom = b.LastMoveFrom;
        previousTo = b.LastMoveTo;
        if (!labeled || flipped != flip)
        {
            for (int i = 0; i < 8; i++)
            {
                files[i].Content = ((char)('a' + (flip ? 7-i : i))).ToString();
                ranks[i].Content = (flip ? 1+i : 8-i).ToString();
            }
            labeled = true;
            flipped = flip;
        }
        SetVisible(badge,annotation != null);
        if (annotation != null)
        {
            int target = Map(annotation.To);
            SetPos(badge,target%8*12.5f+7.5f,target/8*12.5f);
            var (mark, tint) = annotation.Quality switch
            {
                MoveQuality.Brilliant => ("!!",new Color(.02f,.51f,.53f)),
                MoveQuality.Great => ("!",new Color(.13f,.36f,.74f)),
                MoveQuality.Best => ("",new Color(.17f,.49f,.24f)),
                MoveQuality.Excellent => ("+",new Color(.25f,.48f,.17f)),
                MoveQuality.Good => ("=",new Color(.26f,.39f,.48f)),
                MoveQuality.Inaccuracy => ("?!",new Color(.75f,.49f,.04f)),
                MoveQuality.Mistake => ("?",new Color(.84f,.30f,.05f)),
                _ => ("??",new Color(.75f,.10f,.13f))
            };
            symbol.Content = mark;
            badge.Background.Color = tint;
            SetVisible(star,annotation.Quality == MoveQuality.Best);
        }
        int queuedFrom = pending == null ? -1 : pending[0]-'a'+8*(pending[1]-'1');
        int queuedTo = pending == null ? -1 : pending[2]-'a'+8*(pending[3]-'1');
        int check = b.IsInCheck(b.WhiteToMove) ? b.FindKing(b.WhiteToMove) : -1;
        foreach (var piece in pieces) piece.Used = false;
        // Bind the moving sprite before restoring a captured piece on a backward step.
        void Glide(int source,int destination,bool castle=false)
        {
            int code = b.Squares[destination];
            var moving = Array.Find(pieces,p => !p.Used && p.Square==source);
            if (moving != null && moving.Code*code>0)
                moving.Place(code,destination,Map(destination),true,castle);
        }
        if (adjacent && from>=0 && to>=0)
        {
            Glide(from,to);
            if (Math.Abs(b.Squares[to])==6 && Math.Abs(from-to)==2)
            {
                int rank = to & 56;
                bool kingSide = ((reverse ? from : to)&7)==6;
                int corner = rank + (kingSide ? 7 : 0);
                int inner = rank + (kingSide ? 5 : 3);
                Glide(reverse ? inner : corner,reverse ? corner : inner,true);
            }
        }
        // Reserve unmoved pieces first to keep identical pieces from swapping places.
        foreach (var piece in pieces)
            if (!piece.Used && piece.Square >= 0 && b.Squares[piece.Square] == piece.Code)
                piece.Place(piece.Code,piece.Square,Map(piece.Square),false);
        for (int sq = 0; sq < 64; sq++)
        {
            int idx = Map(sq), code = b.Squares[sq];
            bool light = ((sq%8 + sq/8) & 1) != 0;
            Color bg = light ? Light : Dark;
            if (sq == b.LastMoveFrom || sq == b.LastMoveTo) bg = Color.Lerp(bg,Gold,.52f);
            if (sq == queuedFrom || sq == queuedTo)
                bg = Color.Lerp(bg,new Color(.48f,.47f,.99f),.73f);
            if (sq == selected) bg = Gold;
            if (sq == check) bg = new Color(.97f,.38f,.31f);
            bool target = false;
            foreach (var move in legal)
                if (move.To == sq) { target = true; break; }
            if (target && code != 0) bg = new Color(.94f,.57f,.36f);
            if (tiles[idx].Background.Color.value != bg) tiles[idx].Background.Color = bg;
            bool mark = target && code == 0;
            if (marked[idx] != mark) SetVisible(marks[idx],marked[idx] = mark);
            if (code == 0 || Array.Exists(pieces,p => p.Used && p.Square == sq)) continue;
            var sprite = Array.Find(pieces,p => !p.Used && p.Code == code)
                ?? Array.Find(pieces,p => !p.Used && p.Code == 0)
                ?? Array.Find(pieces,p => !p.Used);
            sprite.Place(code,sq,idx,false);
        }
        foreach (var piece in pieces) if (!piece.Used) piece.Hide();
    }

    public void Tick(float dt)
    {
        if (scaleVisible && elapsed < 1)
        {
            elapsed = Mathf.Min(1,elapsed + dt/.28f);
            share = Mathf.Lerp(origin,goal,elapsed*elapsed*(3-2*elapsed));
            PaintScale();
        }
        foreach (var p in pieces) p.Tick(dt);
    }
}
