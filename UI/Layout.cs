using System;
using System.Linq;
using ChaosChess.Audio;
using ChaosChess.Chess;
using ChaosChess.Input;
using DisplayKit.Elements;
using DisplayKit.Enums;
using LabApi.Features.Extensions.DisplayKit;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed partial class ChessScreen
{
    private static readonly Color Background = new(.042f,.08f,.095f);
    private static readonly Color Panel = new(.077f,.133f,.15f);
    private static readonly Color Slate = new(.135f,.208f,.226f);
    private static readonly Color Mint = new(.49f,.91f,.78f);
    private static readonly Color Paper = new(.977f,.96f,.89f);
    private static readonly Color Muted = new(.66f,.757f,.76f);
    private static readonly Color Amber = new(1,.79f,.47f);
    private static readonly Color Danger = new(.48f,.19f,.17f);
    private const float L = 57, W = 36;
    private readonly Button[] actions = new Button[72];
    private int used;
    private DisplayText section, title, caption, body, hint, footer, profile, top;
    private DisplayElement cursor, lobbyArt;
    private readonly DisplayText[] stats=new DisplayText[3];
    private float x = 53, y = 50, sensitivity;
    private bool invert;
    private Button hovered;

    private sealed class Button
    {
        public DisplayElement Root;
        public DisplayText Label;
        public float X,Y,W,H;
        public Color Base;
        public Action Click;
        public bool Contains(float x,float y) => x >= X && x < X+W && y >= Y && y < Y+H;
    }

    private DisplayText whiteClock, blackClock;
    private int shownWhite, shownBlack;

    private void UpdateTime()
    {
        if (table.Control == "off") return;
        void Clock(DisplayText label, bool white, ref int shown)
        {
            int seconds = table.Seconds(white);
            if (shown == seconds) return;
            shown = seconds;
            bool active = table.Result == null && !table.IsWaiting && table.Board.WhiteToMove == white;
            label.Content = (white ? T("БЕЛЫЕ    ","WHITE    ") : T("ЧЁРНЫЕ   ","BLACK   ")) + $"{seconds/60:00}:{seconds%60:00}";
            label.Text.Color = active ? (seconds <= 10 ? Amber : Mint) : Muted;
        }
        Clock(whiteClock,true,ref shownWhite);
        Clock(blackClock,false,ref shownBlack);
    }

    private DisplayElement trophies;
    private readonly DisplayElement[] groups = new DisplayElement[10];
    private readonly DisplayText[] counts = new DisplayText[10];
    private readonly DisplayText[] empty = new DisplayText[2];

    private void BuildTrophies(DisplayElement root)
    {
        trophies = Box(root,L,32,W,6,Color.clear);
        for (int side=0;side<2;side++)
        {
            var strip = Box(trophies,side*51,0,49,100,side == 0 ? Muted : Slate);
            strip.WithBorderRadius(7);
            Color ink = side == 0 ? Background : Paper;
            empty[side] = Label(strip,0,0,100,100,T("Нет взятий","No captures"),ink,18,TextAnchor.MiddleCenter,FontType.RobotoRegular);
            for (int k=0;k<5;k++)
            {
                int i = side*5+k;
                groups[i] = Box(strip,0,0,20,100,Color.clear);
                float height = 100*W*.49f*.20f*.62f*aspect/6;
                height = Mathf.Min(height,94);
                var icon = Box(groups[i],1,(100-height)/2,62,height,Color.clear);
                Piece.Miniature(icon,(side==0 ? -1 : 1)*(k+1));
                counts[i] = Label(groups[i],62,0,38,100,"",ink,19,TextAnchor.MiddleCenter,FontType.RobotoBold);
            }
        }
    }

    private void ShowTrophies(ChessBoard position)
    {
        SetVisible(trophies,true);
        for (int side=0;side<2;side++)
        {
            int usedSlots=0;
            for (int k=0;k<5;k++)
            {
                int i = side*5+k;
                int total = position.CapturedCounts[(side==0 ? 6 : 0)+k+1];
                SetVisible(groups[i],total>0);
                if (total==0) continue;
                SetPos(groups[i],usedSlots++*20,0);
                counts[i].Content = total.ToString();
            }
            SetVisible(empty[side],usedSlots==0);
        }
    }

    private void Build(DisplayElement root)
    {
        // Small checkerboard mark and a shared board for lobby, game and replay.
        for (int i = 0; i < 4; i++)
            Box(root,6+i%2*1.04f,3.15f+i/2*1.85f,.95f,1.67f,i == 1 || i == 2 ? Slate : Mint);
        Label(root,9,1,25,8,"CHAOS  /  CHESS",Paper,23,TextAnchor.MiddleLeft,FontType.RobotoMonoBold);
        top = Label(root,28,1,23,8,"",Mint,20,TextAnchor.MiddleRight);
        profile = Label(root,54,1,42,8,"",Muted,20,TextAnchor.MiddleRight);
        whiteClock = Label(root,54,1,21,8,"",Mint,25,TextAnchor.MiddleCenter);
        blackClock = Label(root,75,1,21,8,"",Muted,25,TextAnchor.MiddleCenter);
        Box(root,54,10,42,80,Panel).WithBorderRadius(16).WithBorder(1,Slate);
        Box(root,L,31.5f,W,.14f,Slate);
        Box(root,L,11.7f,3,.35f,Mint).WithBorderRadius(3);
        for (int i=0;i<6;i++) Box(root,90+i%3*1.04f,84+i/3*1.85f,.95f,1.67f,i%2==0?Slate:Panel);
        section = Label(root,L,13,W,5,"",Mint,20);
        title = Label(root,L,18,W,8,"",Paper,36,TextAnchor.MiddleLeft,FontType.RobotoBold);
        caption = Label(root,L,26,W,5,"",Muted,21,TextAnchor.MiddleLeft,FontType.RobotoRegular);
        body = Label(root,L,33,W,25,"",Paper,22,TextAnchor.UpperLeft,FontType.RobotoMonoRegular);
        hint = Label(root,L,80,W,8,"",Muted,19,TextAnchor.MiddleCenter,FontType.RobotoRegular);
        footer = Label(root,4,94,92,5,"",Muted,20,TextAnchor.MiddleCenter,FontType.RobotoRegular);
        BuildTrophies(root);
        BuildReportPanel(root);
        BuildClub(root);
        for (int i = 0; i < actions.Length; i++)
        {
            var b = new Button { Root = Box(root,0,0,1,1,Slate) };
            b.Root.WithBorderRadius(8);
            b.Label = Label(b.Root,1,0,98,100,"",Paper,22,TextAnchor.MiddleCenter,FontType.RobotoBold);
            actions[i] = b;
        }
        toast=Label(root,25,93,50,6,"",Background,20,TextAnchor.MiddleCenter,FontType.RobotoBold);
        toast.Background.Color=Amber;
        SetVisible(toast,false);
        lobbyArt=Box(root,0,0,100,100,Color.clear);
        Piece.Miniature(Box(lobbyArt,58,42.4f,3.8f,6.7f,Color.clear),-2);
        Piece.Miniature(Box(lobbyArt,58,52.4f,3.8f,6.7f,Color.clear),6);
        for (int i=0;i<3;i++)
        {
            Box(lobbyArt,L+i*12.2f,25.9f,11.55f,4.7f,Slate).WithBorderRadius(6);
            Box(lobbyArt,L+i*12.2f,26.8f,.17f,2.9f,i==0?Mint:i==1?Muted:Amber);
            stats[i]=Label(lobbyArt,L+i*12.2f,25.9f,11.55f,4.7f,"",Paper,18,TextAnchor.MiddleCenter,FontType.RobotoBold);
        }
        if (!session.Spectator)
        {
            cursor = Box(root,x-.62f,y-.62f*aspect,1.24f,1.24f*aspect,Color.clear);
            cursor.WithBorder(2,Background).WithBorderRadius(30);
            Box(cursor,0,0,100,100,Color.clear).WithBorder(2,Paper).WithBorderRadius(30);
            Box(cursor,37,37,26,26,Amber).WithBorderRadius(8);
        }
    }

    private void Btn(float left, float t, float w, float h, string text, Action action, Color? color = null)
    {
        var b = actions[used++];
        b.X = left; b.Y = t; b.W = w; b.H = h;
        b.Base = color ?? Slate;
        b.Root.Background.Color = b.Base;
        b.Label.Content = text;
        b.Label.Text.Align=TextAnchor.MiddleCenter;
        SetRect(b.Label,1,0,98,100);
        float px = aspect < 1.65f ? 25 : 22;
        b.Label.Text.FontSize = Mathf.Clamp(w*21f/Math.Max(1,text.Length),17,px);
        b.Label.Text.Color = b.Base == Mint || b.Base == Amber ? Background : Paper;
        SetRect(b.Root,left,t,w,h);
        SetVisible(b.Root,true);
        b.Click = action;
    }

    private void Pointer(ArcadeInputState input, float dt)
    {
        float oldX = x, oldY = y;
        if (input.VirtualCursorEnabled)
        {
            // Match travel on the two axes in screen pixels.
            x += input.MouseDeltaYaw * sensitivity;
            y -= input.MouseDeltaPitch * sensitivity * (invert ? -aspect : aspect);
        }
        x = Mathf.Clamp(x + ((input.RightHeld ? 1 : 0) - (input.LeftHeld ? 1 : 0))*dt*32,0,99.99f);
        y = Mathf.Clamp(y + ((input.DownHeld ? 1 : 0) - (input.UpHeld ? 1 : 0))*dt*32*aspect,0,99.99f);
        if (x != oldX || y != oldY) SetPos(cursor,x-.62f,y-.62f*aspect);
        int square = board.Point(x,y,(PuzzleTurn || CanPoint) && promotion < 0);
        Button hit = null;
        for (int i = 0; i < used; i++)
            if (actions[i].Click!=null && actions[i].Contains(x,y)) { hit = actions[i]; break; }
        if (hit != hovered)
        {
            if (hovered != null) hovered.Root.Background.Color = hovered.Base;
            hovered = hit;
            if (hit != null) hit.Root.Background.Color = Color.Lerp(hit.Base,Color.white,.19f);
        }
        if (!input.ActionPressed && !input.JumpPressed) return;
        if (report?.Deep == true && x>=L && x<=L+W && y>=32 && y<=45)
        {
            int slots=Math.Min(report.Plies.Count+1,samples.Length);
            int index=Mathf.Clamp((int)((x-L)*slots/W),0,slots-1);
            int target=(int)Math.Round((double)index*report.Plies.Count/(slots-1));
            Step(target-(view<0 ? table.Board.UciHistory.Count : view));
            return;
        }
        if (hit != null) hit.Click();
        else if (square >= 0) Select(square);
    }

    private void Render(bool animate = false)
    {
        hovered = null;
        used = 0;
        var rec = ChessStorage.GetOrCreate(session.Player);
        profile.Content = Table.Clean(session.Player.Nickname) + "     /     " + rec.Elo + " ELO";
        top.Content = session.Spectator ? T("НАБЛЮДАТЕЛЬ","SPECTATOR") : session.FromPoint ? T("ШАХМАТЫ","CHESS") : session.Station == null ? T("КАРТА ХАОСА","CHAOS CARD") : T("ТЕРМИНАЛ  ","TERMINAL  ") + session.Station.Id.ToString("00");
        footer.Content = session.Spectator ? ".chess bot 2    /    .chess host    /    .chess join ID    /    .chess archive    /    .chess exit" :
            (session.Config.EnableVirtualMenuCursor ? T("Мышь или WASD","Mouse or WASD") : "WASD") + "   /   " +
            (session.HasClickItem ? T("ЛКМ или пробел","Click or Space") : T("Пробел","Space")) + T(" — выбор     /     Присесть — назад     /     .chess exit — выход"," to select     /     Crouch to go back     /     .chess exit to quit");
        bool timed = table != null && table.Control != "off";
        SetVisible(profile,!timed);
        SetVisible(whiteClock,timed);
        SetVisible(blackClock,timed);
        shownWhite = shownBlack = -1;
        if (timed) UpdateTime();
        SetVisible(trophies,false);
        SetVisible(graph,false);
        body.Content = hint.Content = "";
        SetVisible(clubPanel,chat);
        SetVisible(lobbyArt,!chat && !archive && table==null && pane==Pane.Lobby);
        if (chat) DrawClub();
        else if (table == null)
        {
            board.SetEvaluation(null,false);
            if (puzzle==null) board.Show(initial,false,-1,targets,false);
            session.Station?.ShowProgress("LOBBY");
            if (pane!=Pane.Lobby) DrawPane(rec,animate);
            else if (archive) DrawArchive();
            else DrawLobby(rec);
        }
        else DrawGame(animate);
        for (int i = used; i < actions.Length; i++)
        {
            SetVisible(actions[i].Root,false);
            actions[i].Click = null;
        }
    }

    private static string WaitingIds() => string.Join(",",Table.Open.Select(t => t.Id));
    private void DrawLobby(ChessEloRecord rec)
    {
        waitingIds = WaitingIds();
        Btn(84,12,9,5.8f,en ? "EN / RU" : "RU / EN",() => SetLanguage(!en));
        section.Content = T("КЛУБ    /    НОВАЯ ПАРТИЯ","CLUB    /    NEW GAME");
        title.Content = T("С кем сыграем?","Choose an opponent");
        caption.Content="";
        stats[0].Content=T("Победы   ","Wins   ")+rec.Wins;
        stats[1].Content=T("Ничьи   ","Draws   ")+rec.Draws;
        stats[2].Content=T("Поражения   ","Losses   ")+rec.Losses;
        Btn(L,33,10.8f,7,white ? T("За белых","White") : T("За чёрных","Black"),() => { white = !white; Render(); });
        Btn(68.6f,33,12.3f,7,level == 5 ? "Stockfish" : T("Уровень   ","Level   ") + level + "   >",() =>
        {
            level = level % (hasStockfish ? 5 : 4) + 1;
            Render();
        });
        Btn(81.7f,33,11.3f,7,control == "off" ? T("Без часов","Untimed") : control,() =>
        {
            control = Table.Controls[(Array.IndexOf(Table.Controls,control)+1)%Table.Controls.Length];
            Render();
        },Amber);
        Btn(L,41.5f,W,8.5f,T("Играть с ботом","Play a bot"),() => Enter(new Table(session.Player,level,white,control)),Mint);
        Btn(L,52,W,7.5f,T("Создать стол","Create a table"),() => Enter(new Table(session.Player,0,white,control)));
        var tables = Table.Open.ToArray();
        if (page * 2 >= tables.Length) page = 0;
        if (tables.Length == 0)
        {
            Note(T("Нет открытых столов","No open tables"),L,63,W,Muted);
        }
        int row = 0;
        foreach (var t in tables.Skip(page*2).Take(2))
            Btn(L,61+row++*6.5f,30,5.7f,$"#{t.Id}    {Table.Clean(t.Host.Nickname)}   /   {ControlName(t)}",() => Enter(Table.Join(session.Player,t.Id)),Amber);
        if (tables.Length > 2) Btn(88,61,5,12,">",() => { page++; Render(); });
        Dashboard(rec);
    }

    private void DrawArchive()
    {
        section.Content = T("02    /    ИСТОРИЯ СЕРВЕРА","02    /    SERVER HISTORY");
        title.Content = T("Архив партий","Game archive");
        var games = ChessStorage.GetBestArchiveSnapshot();
        caption.Content = games.Count > 0 ? T($"Страница   {page+1} / {(games.Count+4)/5}",$"Page   {page+1} / {(games.Count+4)/5}") : T("Здесь появятся завершённые партии","Finished games will appear here");
        int row = 0;
        foreach (var g in games.Skip(page*5).Take(5))
            Row(L,33+row++*8,W,$"#{g.ArchiveId}    {Opponent(Table.Clean(g.WhiteName))}  /  {Opponent(Table.Clean(g.BlackName))}",() => Enter(new Table(g)));
        if (page > 0) Btn(L,75,6,6,"<",() => { page--; Render(); });
        if ((page+1)*5 < games.Count) Btn(87,75,6,6,">",() => { page++; Render(); });
        Btn(64,75,22,6,T("Назад","Back"),Back,Mint);
        hint.Content = ".chess archive ID";
    }

    private void DrawGame(bool animate)
    {
        var live = table.Board;
        var b = view < 0 ? live : ChessBoard.BuildPositionAtPly(live.UciHistory,view);
        int n = live.UciHistory.Count, shown = view < 0 ? n : view;
        var annotation = report != null && shown > 0 && shown <= report.Plies.Count ? report.Plies[shown-1] : null;
        int? evaluation = null;
        if (report != null && table.Result != null)
            evaluation = shown == 0 ? report.InitialCp : annotation?.EvalWhiteCp;
        board.SetEvaluation(evaluation,flip);
        board.Show(b,flip,selected,targets,animate,view < 0 ? table.Premove(session.Player) : null,annotation);
        string last = n == 0 ? "READY" : live.SanHistory[n-1];
        session.Station?.ShowProgress(table.IsWaiting ? "OPEN  /  #" + table.Id : table.Result != null ? table.Score ?? "REVIEW" : $"MOVE  {(n+1)/2}   /   {last}");
        section.Content = table.Level < 0 ? T("АРХИВ    /    ПОВТОР","ARCHIVE    /    REPLAY") : table.Level > 0 ? T("ТРЕНИРОВКА    /    БЕЗ РЕЙТИНГА","PRACTICE    /    UNRATED") : T("СТОЛ  #","TABLE  #") + table.Id + "    /    ELO";
        title.Content = view >= 0 ? $"{(report == null && analysis == null ? T("Просмотр","Replay") : T("Разбор","Review"))}   {view} / {n}" : ResultText() ?? (table.IsWaiting ? T("Ищем соперника","Waiting for a player") :
            table.BotTurn ? T("Бот думает","Bot thinking") : AtLiveBoard ? (live.IsInCheck(live.WhiteToMove) ? T("Шах! Ваш ход","Check! Your turn") : T("Ваш ход","Your turn")) : T("Ход соперника","Opponent's turn"));
        int balance = Table.Material(b);
        string advantage = balance == 0 ? T("Равный материал","Material equal") :
            (balance > 0 ? T("Белые  +","White  +") : T("Чёрные  +","Black  +")) + Math.Abs(balance);
        top.Content = advantage;
        string Short(string name) => name.Length <= 13 ? name : name.Substring(0,12)+"…";
        caption.Content = T("Б   ","W   ") + Short(Opponent(table.White)) + T("     /     Ч   ","     /     B   ") + Short(Opponent(table.Black));
        if (table.Level >= 0) section.Content += "    /    " + ControlName(table);
        if (session.Spectator) footer.Content = ".chess e2e4   /   .chess prev   /   .chess next   /   .chess live   /   .chess exit";
        SetRect(body,L,33,W,25);
        if (confirm)
        {
            title.Content = T("Завершить партию?","End game?");
            body.Content = table.Level == 0 && n >= 2 ? T("Сдача засчитает поражение.","Resigning counts as a loss.") : T("Вернуться к выбору соперника?","Return to the lobby?");
            hint.Content = ".chess back   /   .chess resign";
            Btn(L,53,W,8,T("Продолжить","Continue"),Back,Mint);
            Btn(L,63,W,8,T("Завершить","End game"),() => Command("resign","",true,out _),Danger);
            return;
        }
        if (promotion >= 0)
        {
            title.Content = T("Превращение","Promotion");
            string[] names = { T("Ферзь","Queen"), T("Ладья","Rook"), T("Слон","Bishop"), T("Конь","Knight") };
            for (int i = 0; i < 4; i++)
            {
                string move = ChessMove.SqToStr(selected) + ChessMove.SqToStr(promotion) + "qrbn"[i];
                Btn(L,34+9*i,W,7.5f,names[i],() => Play(move),i == 0 ? Mint : Slate);
            }
            Btn(L,72,W,7,T("Отменить","Cancel"),Back);
            return;
        }
        if (table.IsWaiting)
        {
            body.Content = T("Соперник может войти из меню\nили командой .chess join ","Join from the lobby\nor type .chess join ") + table.Id;
            if (table.Recipient!=null)
            {
                title.Content=T("Личный матч","Private match");
                body.Content=T("Приглашение отправлено.\nМесто за столом закреплено за другом.","Invitation sent.\nThe other seat is reserved for your friend.");
            }
            Btn(L,70,W,8,T("Закрыть стол","Close table"),Lobby);
            return;
        }
        ShowTrophies(b);
        SetRect(body,L,39,W,18);
        string history = "";
        for (int i = Math.Max(0, ((shown+1)/2 - 3)*2); i < shown; i += 2)
            history += $"{i/2+1,3}.   {live.SanHistory[i],-10} {(i+1 < shown ? live.SanHistory[i+1] : "")}\n";
        body.Content = shown == 0 ? T("Начальная позиция","Starting position") : history;
        Btn(L,58,8,6,"|<",() => Step(-100000));
        Btn(66.3f,58,8,6,"<",() => Step(-1));
        Btn(75.6f,58,8,6,">",() => Step(1));
        Btn(85,58,8,6,">|",() => Step(100000));
        Btn(L,66,17.4f,6.5f,T("Перевернуть","Flip board"),() => { flip = !flip; Render(); });
        Btn(75.6f,66,17.4f,6.5f,table.Result == null ? T("Сдаться","Resign") : T("В меню","Lobby"),Back,table.Result == null ? Danger : Slate);
        if (table.Result != null)
        {
            if (table.CanRematch)
            {
                string label = table.RematchOffer == null ? T("Реванш","Rematch") :
                    table.RematchOffer == session.Player ? T("Ожидаем ответ","Waiting") : T("Принять реванш","Accept rematch");
                Btn(75.6f,74,17.4f,6.5f,label,() => Command("rematch","",true,out _),Amber);
            }
            if (report == null && n > 0) Btn(L,74,table.CanRematch ? 17.4f : W,6.5f,analysis == null ? T("Разбор","Review") : T("Идёт разбор…","Analyzing…"),Analyze,Mint);
            hint.Content = table.CanRematch ? ".chess analyze    /    .chess rematch" : n > 0 ? ".chess analyze" : "";
            if (analysis != null) hint.Content = ProgressText();
            if (report != null)
            {
                string note = annotation == null ? "" : T("    /    Выбор движка   ","    /    Best   ") + annotation.BestSan;
                if (shown == 0) Btn(L,74,table.CanRematch ? 17.4f : W,6.5f,T("Первый ход   >","First move   >"),() => Step(1),Mint);
                hint.Content = T($"Точность   {report.WhiteAccuracyPct}%  /  {report.BlackAccuracyPct}%{note}",$"Accuracy   {report.WhiteAccuracyPct}%  /  {report.BlackAccuracyPct}%{note}");
                DrawReport(shown,annotation);
                if (shown > 0 && shown <= report.Plies.Count)
                {
                    var ply = report.Plies[shown-1];
                    string[] quality = { T("Блестящий","Brilliant"), T("Сильный","Great"), T("Лучший","Best"), T("Отличный","Excellent"), T("Хороший","Good"), T("Неточность","Inaccuracy"), T("Ошибка","Mistake"), T("Зевок","Blunder") };
                    Btn(L,74,table.CanRematch ? 17.4f : W,6.5f,$"{ply.San}   {quality[(int)ply.Quality]}",() => Step(1),Mint);
                }
            }
        }
        else if (view >= 0) Btn(L,74,W,7,T("К партии","Resume"),() => Step(100000),Mint);
        else
        {
            string pending = table.Premove(session.Player);
            hint.Content = table.IsWhite(session.Player) ? T("Вы играете белыми","You play white") : T("Вы играете чёрными","You play black");
            if (table.DrawOffer != null && table.DrawOffer != session.Player)
            {
                Btn(L,74,17.4f,6.5f,T("Принять ничью","Accept draw"),() => Command("accept","",true,out _),Mint);
                Btn(75.6f,74,17.4f,6.5f,T("Отклонить","Decline"),() => Command("decline","",true,out _));
                hint.Content = ".chess accept    /    .chess decline";
            }
            else
            {
                if (table.Level == 0 && n >= 2)
                    Btn(L,74,17.4f,6.5f,table.DrawOffer == null ? T("Предложить ничью","Offer draw") : T("Предложено","Draw offered"),() => Command("draw","",true,out _));
                if (pending != null)
                    Btn(75.6f,74,17.4f,6.5f,T("Отмена   ","Cancel   ")+pending,() => Command("cancel","",true,out _),Amber);
                if (!AtLiveBoard)
                    hint.Content = pending != null ? T("Премув   ","Premove   ")+pending+"    /    .chess cancel" :
                        session.Spectator ? ".chess pre g1f3    /    .chess draw" : T("Можно выбрать ход заранее","You can premove now");
            }
        }
        if (error != null) hint.Content = error;
    }
}
