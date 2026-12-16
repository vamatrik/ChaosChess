using DisplayKit.Elements;
using DisplayKit.Enums;
using DisplayKit.Interfaces;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChaosChess.UI;

public static class ArcadeUiHelper
{
    public static DisplayElement Box(
        IDisplayElement parent,
        float leftPct,
        float topPct,
        float widthPct,
        float heightPct,
        Color background)
    {
        var el = new DisplayElement(parent);
        el.Position.Position = Position.Absolute;
        el.Position.Left = Length.Percent(leftPct);
        el.Position.Top = Length.Percent(topPct);
        el.Size.Width = Length.Percent(widthPct);
        el.Size.Height = Length.Percent(heightPct);
        el.Background.Color = background;
        return el;
    }

    public static DisplayText Label(
        IDisplayElement parent,
        float leftPct,
        float topPct,
        float widthPct,
        float heightPct,
        string content,
        Color color,
        float fontSizePx,
        TextAnchor align = TextAnchor.MiddleLeft,
        FontType font = FontType.RobotoMonoBold)
    {
        var txt = new DisplayText(parent, content);
        txt.Position.Position = Position.Absolute;
        txt.Position.Left = Length.Percent(leftPct);
        txt.Position.Top = Length.Percent(topPct);
        txt.Size.Width = Length.Percent(widthPct);
        txt.Size.Height = Length.Percent(heightPct);
        txt.Text.Color = color;
        txt.Text.FontSize = fontSizePx;
        txt.Text.Font = font;
        txt.Text.Align = align;
        txt.Text.Wrap = WhiteSpace.Normal;
        return txt;
    }

    public static void SetRect(DisplayElement el, float leftPct, float topPct, float widthPct, float heightPct)
    {
        el.Position.Left = Length.Percent(leftPct);
        el.Position.Top = Length.Percent(topPct);
        el.Size.Width = Length.Percent(widthPct);
        el.Size.Height = Length.Percent(heightPct);
    }

    public static void SetRect(DisplayText txt, float leftPct, float topPct, float widthPct, float heightPct)
    {
        txt.Position.Left = Length.Percent(leftPct);
        txt.Position.Top = Length.Percent(topPct);
        txt.Size.Width = Length.Percent(widthPct);
        txt.Size.Height = Length.Percent(heightPct);
    }

    public static void SetPos(DisplayElement el, float leftPct, float topPct)
    {
        el.Position.Left = Length.Percent(leftPct);
        el.Position.Top = Length.Percent(topPct);
    }

    public static void SetVisible(IDisplayElement el, bool visible)
    {
        el.Display.Display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

}
