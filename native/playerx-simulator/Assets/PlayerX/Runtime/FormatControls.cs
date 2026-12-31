using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using FingerTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace PlayerX.Practice
{
    // One EnhancedTouch lifecycle and one active camera. Releasing the
    // practice renderer does not discard its graded Session or replay.
    public sealed partial class PracticeGame
    {
        private FormatGame match;
        private FormatView arena;
        private FootballTakes savedTakes;
        private VisualMode savedQuality;
        private Lighting savedLight;
        private bool choosing, matchPaused, waitForRelease;
        private GUIStyle matchText;
        private static readonly string[] Angles = { "TV", "Pro", "3D" };
        private static readonly string[] Notices = {
            "Σέντρα", "Παιχνίδι", "Πάσα", "Σέντρα", "Σουτ", "Δοκάρι", "Απόκρουση", "ΓΚΟΛ!", "Άουτ", "Λήξη"
        };
        private static Rect OpenMatch => new Rect(338,73,137,45);
        private float MatchWidth => hud.Reset.xMax+10;
        private float MatchHeight => hud.Map.yMax+12;
        private Rect Window => new Rect((MatchWidth-652)/2,(MatchHeight-328)/2,652,328);
        private Rect Choice(int i) => new Rect(Window.x+22+(i%2)*309,Window.y+70+(i/2)*79,299,69);
        private Rect Back => new Rect(Window.x+22,Window.y+241,608,64);
        private Rect Continue => new Rect(Window.x+22,Window.y+78,608,68);
        private Rect Restart => new Rect(Window.x+22,Window.y+157,608,68);
        private Rect SwitchCam => new Rect(MatchWidth-244,10,135,52);
        private Rect PauseGame => new Rect(MatchWidth-103,10,93,52);
        private bool OffBall => match.Weekly!=null && match.Owner!=match.Controlled;
        private bool CanPass => !OffBall || match.Owner>=0 && match.Owner<match.Field.Size;
        private bool InGoal => match.Weekly?.Role==FormatRole.Keeper;

        private void StartMatch(int size, WeeklyScene scene=null)
        {
            Cancel();
            if (view != null)
            {
                savedTakes=view.Takes;
                savedLight=view.Conditions;
                savedQuality=view.Requested;
                view.Lens.transform.parent.gameObject.SetActive(false);
                view.Dispose();
                view=null;
            }
            arena?.Dispose();
            arena=null;
            try
            {
                match=scene==null ? new FormatGame(size) : new FormatGame(scene);
                arena=new FormatView(transform,match,savedQuality,savedLight,savedTakes);
                choosing=matchPaused=false;
                waitForRelease=true;
            }
            catch (System.Exception failure)
            {
                Debug.LogException(failure);
                ReturnToPractice();
            }
        }

        private void ReturnToPractice()
        {
            Cancel();
            arena?.Dispose();
            arena=null;
            match=null;
            choosing=matchPaused=waitForRelease=false;
            if (view != null) return;
            view=new MatchView(transform,savedTakes,reviewedOutfield) { Conditions=savedLight };
            SetQuality(savedQuality);
            view.Draw(game,eye,game.CameraYaw,closeReplay);
        }

        private Vector2 MatchMap(Point point)
        {
            var r=hud.Map;
            return new Vector2(r.x+point.X*r.width/match.Field.Length,r.y+point.Y*r.height/match.Field.Width);
        }

        private static bool Press(Key key) => Keyboard.current!=null && Keyboard.current[key].wasPressedThisFrame;

        private bool Tap(Rect rect)
        {
            var mouse=Mouse.current;
            if (mouse!=null && mouse.leftButton.wasPressedThisFrame &&
                rect.Contains(hud.Local(mouse.position.ReadValue()))) return true;
            var touches=FingerTouch.activeTouches;
            for (int i=0;i<touches.Count;i++)
                if (touches[i].began && rect.Contains(hud.Local(touches[i].screenPosition))) return true;
            return false;
        }

        private bool HandleMatch()
        {
            var keys=Keyboard.current;
            var mouse=Mouse.current;
            var touches=FingerTouch.activeTouches;
            bool Held(Key k) => keys!=null && keys[k].isPressed;
            if (weeklyOpen || match?.Weekly!=null && (matchPaused || match.Finished))
            {
                HandleWeekly();
                return true;
            }
            if (choosing)
            {
                if (Press(Key.Escape) || Tap(Back)) { ReturnToPractice(); return true; }
                for (int i=0;i<4;i++)
                    if (Press((Key)((int)Key.Digit1+i)) || Tap(Choice(i))) { StartMatch(5+i*2); break; }
                return true;
            }
            if (match==null)
            {
                if (Press(Key.U) || Tap(OpenWeekly))
                {
                    Cancel();
                    weeklyOpen=true;
                    return true;
                }
                if (!(Press(Key.M) || Tap(OpenMatch))) return false;
                Cancel();
                choosing=true;
                return true;
            }
            if (waitForRelease)
            {
                waitForRelease=touches.Count>0 || mouse!=null && mouse.leftButton.isPressed ||
                               keys!=null && keys.anyKey.isPressed;
                return true;
            }
            if (matchPaused || match.Finished)
            {
                if (Tap(Back) || Press(Key.Escape)) ReturnToPractice();
                else if (Tap(Restart) || Press(Key.M)) choosing=true;
                else if (Tap(Continue) || Press(Key.P) || Press(Key.Enter))
                {
                    if (match.Finished) StartMatch(match.Field.Size);
                    else { matchPaused=false; waitForRelease=true; }
                }
                return true;
            }
            if (Press(Key.P) || Press(Key.Escape) || Tap(PauseGame)) { Cancel(); return true; }
            if (Press(Key.C) || Tap(SwitchCam)) arena.ChangeCamera();
            float dt=Mathf.Min(.2f,Time.unscaledDeltaTime);
            float Axis(Key plus,Key minus) => (Held(plus)?1:0)-(Held(minus)?1:0);
            var direction=new Vector2(Axis(Key.D,Key.A)+Axis(Key.RightArrow,Key.LeftArrow),
                                      Axis(Key.W,Key.S)+Axis(Key.UpArrow,Key.DownArrow));
            bool sprint=Held(Key.LeftShift)||Held(Key.RightShift);
            kick=CanPass && (Press(Key.Space)||Tap(hud.Pass)) ? Kick.Pass :
                 !OffBall && (Press(Key.X)||Tap(hud.Cross)) ? Kick.Cross :
                 !OffBall && (Press(Key.F)||Tap(hud.Shot)) ? Kick.Shot : Kick.None;
            target=0;
            void Touch(int id, Vector2 at, Vector2 delta, bool began, bool ended)
            {
                if (began)
                {
                    if ((at-hud.Stick).sqrMagnitude<90*90 && stick==NoPointer) stick=id;
                    else if (!OffBall && hud.Map.Contains(at))
                    {
                        float closest=19;
                        for (int i=1;i<match.Field.Size;i++)
                        {
                            if (i==match.Controlled) continue;
                            float d=Vector2.Distance(at,MatchMap(match.Players[i].Position));
                            if (d>=closest) continue;
                            target=match.Players[i].Number;
                            kick=Kick.Pass;
                            closest=d;
                        }
                    }
                    else if (arena.CameraMode==2 && look==NoPointer && at.y>66 &&
                             at.x<hud.Cut.x) look=id;
                }
                if (stick==id)
                {
                    Vector2 drag=(at-hud.Stick)/53;
                    travel=ended || drag.magnitude<.12f ? default : Vector2.ClampMagnitude(new Vector2(drag.x,-drag.y),1);
                    if (ended) stick=NoPointer;
                }
                if (look==id)
                {
                    if (ended) look=NoPointer;
                    else if (!began && arena.CameraMode==2) arena.Orbit(delta.x*.32f,delta.y*.24f,0);
                }
            }
            for (int i=0;i<touches.Count;i++)
            {
                var touch=touches[i];
                Touch(touch.touchId,hud.Local(touch.screenPosition),touch.delta/hud.Scale,touch.began,touch.ended);
            }
            if (mouse!=null && (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame))
                Touch(MousePointer,hud.Local(mouse.position.ReadValue()),mouse.delta.ReadValue()/hud.Scale,
                      mouse.leftButton.wasPressedThisFrame,mouse.leftButton.wasReleasedThisFrame);
            if (arena.CameraMode==2)
                arena.Orbit(Axis(Key.E,Key.Q)*dt*110,0,mouse==null ? 0 : -mouse.scroll.y.ReadValue()*.012f);
            if (stick!=NoPointer) { direction=travel; sprint=direction.magnitude>.91f; }
            Point move=arena.Direction(Vector2.ClampMagnitude(direction,1));
            match.Advance(dt,new Controls(move,sprint,kick,target,move.Y*match.Field.GoalWidth*.44f,
                                          cut:!InGoal && (Press(Key.Z)||Tap(hud.Cut))));
            arena.Draw(dt);
            return true;
        }

        private void DrawMatch()
        {
            matchText ??= new GUIStyle(GUI.skin.label) {
                alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,padding=new RectOffset(0,0,0,0),wordWrap=false
            };
            var safe=Screen.safeArea;
            if (safe.width<1 || safe.height<1) safe=new Rect(0,0,Screen.width,Screen.height);
            Matrix4x4 old=GUI.matrix;
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.xMin,Screen.height-safe.yMax,0),Quaternion.identity,
                                     new Vector3(hud.Scale,hud.Scale,1));
            const int dark=0x091315,card=0x1b2d30,red=0xc51e39,blue=0x1559c3;
            void Fill(Rect r,int colour,int alpha=247)
            {
                GUI.color=new Color32((byte)(colour>>16),(byte)(colour>>8),(byte)colour,(byte)alpha);
                GUI.DrawTexture(r,Texture2D.whiteTexture);
                GUI.color=Color.white;
            }
            void Box(Rect r,string value,int colour=card,int size=16)
            {
                Fill(r,colour);
                matchText.fontSize=size;
                matchText.normal.textColor=colour==Ground.Lime ? Color.black : Color.white;
                GUI.Label(r,value,matchText);
            }
            if (weeklyOpen || match?.Weekly!=null && (matchPaused || match.Finished))
            {
                DrawWeekly();
                GUI.matrix=old;
                return;
            }
            if (match==null)
            {
                Box(OpenMatch,"Αγώνας   M",Ground.Lime);
                Box(OpenWeekly,"Άσκηση εβδομάδας   U");
            }
            else
            {
                int sec=match.Tick/20;
                Box(new Rect(10,10,139,52),$"ΕΡΥΘΡΟΙ   {match.Possession}%",red);
                Box(new Rect(149,10,85,52),$"{match.Home}  –  {match.Away}",dark,21);
                Box(new Rect(234,10,139,52),$"ΜΠΛΕ   {100-match.Possession}%",blue);
                Box(new Rect(373,10,152,52),$"{sec/60:00}:{sec%60:00}   {match.Field.Size}v{match.Field.Size}",dark);
                Box(new Rect(10,65,191,34),$"#{match.Players[match.Controlled].Number}   {Notices[(int)match.Event]}",dark);
                Box(SwitchCam,"Κάμερα   "+Angles[arena.CameraMode]+"  C");
                Box(PauseGame,"Παύση  P");
                if (CanPass) Box(hud.Pass,OffBall ? "Ζήτα πάσα" : "Πάσα  Space");
                if (!InGoal) Box(hud.Cut,"Τάκλιν  Z");
                if (!OffBall)
                {
                    Box(hud.Cross,"Σέντρα  X");
                    Box(hud.Shot,InGoal ? "Διώξε  F" : "Σουτ  F",Ground.Lime);
                }
                var stickPos=hud.Stick;
                Fill(new Rect(stickPos.x-61,stickPos.y-61,122,122),dark,158);
                var dot=stickPos+new Vector2(travel.x,-travel.y)*44;
                Fill(new Rect(dot.x-17,dot.y-17,34,34),Ground.Lime);
                Fill(hud.Map,0x0d392f,225);
                Fill(new Rect(hud.Map.center.x,hud.Map.y,1,hud.Map.height),Ground.White,130);
                foreach (var actor in match.Players)
                {
                    Vector2 p=MatchMap(actor.Position);
                    if (actor.Index==match.Controlled) Fill(new Rect(p.x-6,p.y-6,12,12),Ground.Lime);
                    Fill(new Rect(p.x-4,p.y-4,8,8),actor.Side==0 ? 0xff405d : 0x508fff);
                }
                Vector2 ball=MatchMap(match.Ball);
                Fill(new Rect(ball.x-3,ball.y-3,6,6),Ground.White);
                Box(new Rect(MatchWidth/2-204,MatchHeight-44,408,32),arena.CameraMode==2 ?
                    "Q/E ή σύρε για περιστροφή   ·   Ροδέλα για ζουμ" :
                    OffBall ? (InGoal ? "Κινήσου στη γραμμή" : "Κινήσου στον χώρο") +
                        (CanPass ? "   ·   Space για να ζητήσεις πάσα" : "") :
                    "WASD   ·   Shift  Σπριντ   ·   Χάρτης για πάσα",dark,14);
            }
            if (choosing || match!=null && (matchPaused || match.Finished))
            {
                Fill(new Rect(0,0,MatchWidth,MatchHeight),dark,176);
                Fill(Window,dark);
                Box(new Rect(Window.x+22,Window.y+9,608,50),choosing ? "Αγώνας  ·  3 λεπτά  ·  Παίζεις με τους ερυθρούς" :
                    (match.Finished ? "Λήξη   " : "Παύση   ")+match.Home+" – "+match.Away,dark,20);
                if (choosing)
                {
                    for (int i=0;i<4;i++)
                    {
                        var field=new FormatPitch(5+2*i);
                        Box(Choice(i),$"{i+1}     {field.Size}v{field.Size}   ·   {field.Length} × {field.Width} μ.\nΤέρμα   {field.GoalWidth} × {field.Bar} μ.");
                    }
                }
                else
                {
                    Box(Continue,match.Finished ? "Νέος αγώνας    Enter" : "Συνέχεια    P",Ground.Lime);
                    Box(Restart,"Άλλη διάσταση   M");
                }
                Box(Back,"Επιστροφή στην προπόνηση   Esc");
            }
            GUI.matrix=old;
        }
    }
}
