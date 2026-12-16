using System;
using System.Linq;
using ChaosChess.Audio;
using ChaosChess.Chess;
using UnityEngine;
using static ChaosChess.UI.ArcadeUiHelper;

namespace ChaosChess.UI;

internal sealed partial class ChessScreen
{
    private enum Pane { Lobby, Profile, Leaders, Mouse, Puzzle }
    private Pane pane;
    private readonly Personal personal;
    private ChessEloRecord viewed;
    private bool fromLeaders, saveFailed, wrong;
    private int rankPage;
    private Daily puzzle;
    private float replyDelay;
    private bool PuzzleTurn => puzzle!=null && !puzzle.Done && puzzle.Ply!=1;
    private float DefaultSpeed => Mathf.Clamp(Options.MenuCursorSensitivity,.25f,12f);

    private void Navigate(Pane next, ChessEloRecord player=null)
    {
        ClearSelection();
        archive=chat=false;
        pane=next;
        fromLeaders=player!=null;
        viewed=player;
        puzzle=next==Pane.Puzzle ? new Daily(Daily.Today) : null;
        wrong=saveFailed=false;
        Render();
    }

    private void Dashboard(ChessEloRecord self)
    {
        SetVisible(profile,false);
        Btn(54,2,14,6,T("Профиль","Profile")+"   "+self.Elo,()=>Navigate(Pane.Profile));
        Btn(69,2,13,6,T("Лидеры","Leaders"),()=>{rankPage=0;Navigate(Pane.Leaders);});
        Btn(83,2,13,6,T("Мышь  ","Mouse  ")+sensitivity.ToString("0.##")+"×",()=>Navigate(Pane.Mouse));
        bool club=CanChat;
        if (club)
            Btn(L,74,W,7,T("ШАХМАТНЫЙ КЛУБ    /    ЧАТ","CHESS CLUB    /    CHAT")+(newPosts>0?"   +"+newPosts:""),OpenClub,Amber);
        float y=club?82:75;
        Btn(L,y,15,6,T("Задача дня","Daily puzzle")+(personal.Last==Daily.Today?"  +":""),()=>Navigate(Pane.Puzzle),Mint);
        Btn(73,y,12,6,T("Архив","Archive"),()=>{page=0;archive=true;Render();});
        Btn(86,y,7,6,T("Выход","Exit"),session.Close);
        if (session.Spectator) hint.Content=".chess daily   /   .chess leaders   /   .chess profile";
    }

    private void DrawPane(ChessEloRecord self,bool animate)
    {
        if (pane==Pane.Puzzle) { DrawPuzzle(animate); return; }
        section.Content=T("КЛУБ    /    СЕРВЕР","CLUB    /    SERVER");
        if (pane==Pane.Mouse)
        {
            title.Content=T("Скорость курсора","Cursor speed");
            caption.Content=T("Для низкой сенсы в игре увеличьте множитель","Increase the multiplier for low in-game sensitivity");
            Btn(L,35,7,9,"–",()=>ChangeSpeed(Math.Max(.25f,sensitivity-.25f),invert));
            Note(sensitivity.ToString("0.##")+" ×",65,36,20,Mint,32);
            Btn(86,35,7,9,"+",()=>ChangeSpeed(Math.Min(12,sensitivity+.25f),invert));
            int i=0;
            foreach (float speed in new[]{.5f,1f,2f,4f,8f,12f})
                Btn(L+6.1f*i++,47,5.5f,7,speed+"×",()=>ChangeSpeed(speed,invert),speed==sensitivity?Mint:Slate);
            Btn(L,57,W,7,T("Инверсия Y","Invert Y")+"    /    "+(invert?T("Вкл","On"):T("Выкл","Off")),()=>ChangeSpeed(sensitivity,!invert));
            Btn(L,66,W,7,T("Сбросить настройки","Reset to default"),()=>ChangeSpeed(0,false));
            hint.Content=saveFailed?T("Не удалось сохранить","Could not save"):T("Если скорость велика, используйте WASD","Use WASD if the cursor is too fast");
        }
        else
        {
            var ranks=ChessStorage.Rankings();
            int Rank(ChessEloRecord r)=>ranks.FindIndex(u=>u.UserId==r.UserId)+1;
            if (pane==Pane.Leaders)
            {
                title.Content=T("Таблица лидеров","Leaderboard");
                caption.Content=T("Место      Игрок","Rank      Player");
                Note(T("Рейтинг","Rating"),84.5f,25.5f,8.5f,Muted,18);
                rankPage=Math.Min(rankPage,Math.Max(0,(ranks.Count-1)/5));
                int pos=rankPage*5;
                foreach(var r in ranks.Skip(pos).Take(5))
                {
                    float y=33+8*(pos%5);
                    pos++;
                    var tint=pos==1?Amber:r.UserId==self.UserId?Mint:Slate;
                    void Open()=>Navigate(Pane.Profile,r);
                    Row(L,y,27,"#"+pos+"    "+Table.Clean(r.Name),Open,tint);
                    Btn(84.5f,y,8.5f,7,r.Elo.ToString(),Open,tint);
                }
                if (ranks.Count==0) Note(T("Сыграйте первую партию на рейтинг","Play the first rated game"),L,43,W,Muted);
                if (rankPage>0) Btn(L,74,7,6,"<",()=>{rankPage--;Render();});
                if (pos<ranks.Count) Btn(86,74,7,6,">",()=>{rankPage++;Render();});
                hint.Content=Rank(self)>0?T("Ваше место   #","Your rank   #")+Rank(self):T("Пока без места","Unranked");
            }
            else
            {
                var r=viewed??self;
                title.Content=Table.Clean(r.Name);
                caption.Content=Rank(r)>0?T("Место на сервере   #","Server rank   #")+Rank(r):T("Нет рейтинговых партий","No rated games");
                Note(r.Elo+"   ELO",L,34,17,Amber,29);
                Note(T("Партий   ","Games   ")+r.Games,75,34,18,Paper,22);
                Row(L,43,W,T("Победы","Wins")+"     "+r.Wins+"     /     "+(r.Games==0?"—":(100d*r.Wins/r.Games).ToString("0.#")+"%"),null,Mint);
                Row(L,51,17.5f,T("Ничьи   ","Draws   ")+r.Draws,null);
                Row(75,51,18,T("Поражения   ","Losses   ")+r.Losses,null);
                if (r.UserId==self.UserId)
                {
                    Note(T("Задачи дня   /   решено  ","Daily puzzles   /   solved  ")+personal.Total+T("    ·    серия  ","    ·    streak  ")+personal.Current(Daily.Today),L,59,W,Muted,18);
                    Btn(L,66,W,6,T("Задача дня","Daily puzzle"),()=>Navigate(Pane.Puzzle),Amber);
                }
                hint.Content=T("Учитываются только рейтинговые партии","Rated games only");
            }
        }
        Btn(65,74,20,6,fromLeaders?T("К лидерам","Leaderboard"):T("В лобби","Lobby"),Back,Mint);
    }

    private bool ChangeSpeed(float speed,bool reverse)
    {
        personal.Speed=speed;
        sensitivity=speed==0?DefaultSpeed:speed;
        personal.Invert=invert=reverse;
        saveFailed=!personal.Save();
        if (table==null && !chat) Render();
        return !saveFailed;
    }

    private void DrawPuzzle(bool animate)
    {
        var p=puzzle;
        board.Show(p.Board,p.Black,selected,targets,animate);
        section.Content=T("ЗАДАЧА ДНЯ    /    МАТ В ДВА","DAILY PUZZLE    /    MATE IN TWO");
        title.Content=p.Done?T("Мат! Задача решена","Checkmate! Solved"):p.Ply==1?T("Ответ соперника","Opponent replies"):
            p.Black?T("Ход чёрных","Black to move"):T("Ход белых","White to move");
        caption.Content=T("Ход   ","Move   ")+(p.Ply<2?1:2)+" / 2      "+T("Ошибок   ","Mistakes   ")+p.Errors;
        Note(p.Done?T("Серия   ","Streak   ")+personal.Current(Daily.Today):wrong?T("Есть ход сильнее","Find a stronger move"):
            p.Ply==0?T("Найдите решающий шах","Find the decisive check"):p.Ply==1?"…":T("Поставьте мат","Deliver checkmate"),L,38,W,wrong?Amber:Mint,24);
        if (PuzzleTurn)
            Btn(L,50,W,7,p.Hint?T("Фигура на ","Piece on ")+p.Line[p.Ply].Substring(0,2):T("Подсказка","Hint"),()=>{p.Hint=true;Render();});
        if (p.Done) Note(string.Join("    ",p.Line),L,50,W,Paper);
        Btn(L,65,W,7,T("Начать заново","Restart"),()=>Navigate(Pane.Puzzle));
        Btn(L,74,W,6,T("В лобби","Lobby"),()=>Navigate(Pane.Lobby),Mint);
        hint.Content=saveFailed?T("Результат не сохранён","Result not saved"):T("Новая задача в 00:00 UTC","Next puzzle at 00:00 UTC");
    }
    private bool PuzzleMove(string uci)
    {
        if (!PuzzleTurn) return false;
        ClearSelection();
        wrong=!puzzle.Move(uci);
        if (!wrong)
        {
            if (puzzle.Done) saveFailed=!personal.Solved(puzzle.Day);
            else replyDelay=.55f;
            session.Sound(puzzle.Done?ArcadeSfx.Finish:ArcadeSfx.ChessCheck);
        }
        Render(!wrong);
        return !wrong;
    }

}