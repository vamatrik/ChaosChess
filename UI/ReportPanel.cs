using System;
using ChaosChess.Chess;
using DisplayKit.Elements;
using DisplayKit.Enums;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed partial class ChessScreen
{
    private DisplayElement graph, marker;
    private readonly DisplayElement[] samples = new DisplayElement[48];
    private ChessGameReport plotted;

    private string ProgressText() => review.Progress < 0 ? T("Разбор в очереди","Review queued") :
        review.Failure != null || !hasStockfish ? T("Встроенный анализ…","Local review…") :
        $"Stockfish    {review.Progress} / {table.Board.UciHistory.Count}";

    private void BuildReportPanel(DisplayElement root)
    {
        graph = Box(root,L,32,W,13,Background);
        Box(graph,0,49.5f,100,1,Muted);
        for (int i=0;i<samples.Length;i++)
            samples[i] = Box(graph,0,50,1,1,Paper);
        marker = Box(graph,0,0,.65f,100,Amber);
    }

    private void DrawReport(int shown,AnalyzedPly ply)
    {
        if (!report.Deep)
        {
            section.Content = T("ВСТРОЕННЫЙ АНАЛИЗ","LOCAL REVIEW");
            return;
        }
        SetVisible(trophies,false);
        SetVisible(graph,true);
        int n=report.Plies.Count;
        if (plotted!=report)
        {
            plotted=report;
            int bars=Math.Min(n+1,samples.Length);
            for (int i=0;i<samples.Length;i++)
            {
                SetVisible(samples[i],i<bars);
                if (i>=bars) continue;
                int index=(int)Math.Round((double)i*n/(bars-1));
                int cp=index==0 ? report.InitialCp : report.Plies[index-1].EvalWhiteCp;
                float height=1+48*(float)Math.Tanh(Math.Abs(cp)/450.0);
                SetRect(samples[i],i*100f/bars,cp>=0 ? 50-height : 50,97f/bars,height);
                samples[i].Background.Color = cp>=0 ? Paper : Mint;
            }
        }
        int slots = Math.Min(n+1,samples.Length);
        SetPos(marker,(.5f+shown*(slots-1f)/n)*100/slots-.325f,0);
        SetRect(body,L,46,W,11);
        int eval=ply?.EvalWhiteCp ?? report.InitialCp;
        string value = Math.Abs(eval)==30000 ? (eval>0 ? "1-0" : "0-1") :
            (ply?.MateWhite ?? 0)!=0 ? (eval>0 ? "+M" : "-M")+Math.Abs(ply.MateWhite) :
            (eval/100.0).ToString("+0.00;-0.00;0.00",System.Globalization.CultureInfo.InvariantCulture);
        section.Content="STOCKFISH    /    "+value+(ply==null ? "" : T("    /    Глубина ","    /    Depth ")+ply.Depth);
        body.Content=ply==null ? T("Выберите позицию на графике","Select a position on the chart") :
            T("Вместо ","Instead of ")+ply.San+"    /    "+ply.Variation;
        if (ply != null && ply.BestSan==ply.San)
            body.Content=T("Вариант   ","Line   ")+ply.Variation;
        hint.Content=T("Точность   ","Accuracy   ")+report.WhiteAccuracyPct+"%  /  "+report.BlackAccuracyPct+"%"+
            (ply==null ? "" : T("     Выбор движка   ","     Best   ")+ply.BestSan);
    }
}