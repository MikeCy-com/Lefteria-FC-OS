using System.Threading;
using System.Threading.Tasks;
using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PlayerX.Practice
{
    // Match input and layout share the practice safe area. No automatic
    // clipboard reads, saved code, account session or profile on this device.
    public sealed partial class PracticeGame
    {
        private const string Hex="0123456789ABCDEF";
        private static readonly Key[] WeeklyKeys={
            Key.Digit0,Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4,Key.Digit5,Key.Digit6,Key.Digit7,
            Key.Digit8,Key.Digit9,Key.A,Key.B,Key.C,Key.D,Key.E,Key.F
        };
        private static readonly Key[] NumKeys={
            Key.Numpad0,Key.Numpad1,Key.Numpad2,Key.Numpad3,Key.Numpad4,
            Key.Numpad5,Key.Numpad6,Key.Numpad7,Key.Numpad8,Key.Numpad9
        };
        private readonly WeeklyLoad weeklyCode=new WeeklyLoad();
        private CancellationTokenSource weeklyCancel;
        private Task<WeeklyScene> weeklyRequest;
        private WeeklyScene briefing;
        private bool weeklyOpen;
        private string weeklyError;
        private double weeklyDeadline;
        private GUIStyle weeklyLabel;

        private static Rect OpenWeekly => new Rect(483,73,203,45);
        private Rect Panel(float x,float y,float width,float height) =>
            new Rect((MatchWidth-792)*.5f+x,(MatchHeight-388)*.5f+y,width,height);
        private Rect Digit(int i) => Panel(24+i%8*94,154+i/8*64,86,56);
        private Rect WeekBack => Panel(24,309,178,56);
        private Rect DeleteDigit => Panel(210,309,151,56);
        private Rect PasteDigits => Panel(369,309,164,56);
        private Rect LoadScene => Panel(541,309,227,56);
        private Rect WeekMiddle => Panel(210,309,216,56);
        private Rect WeekStart => Panel(434,309,334,56);

        private void StopLoad()
        {
            weeklyCancel?.Cancel();
            weeklyCancel?.Dispose();
            weeklyCancel=null;
            weeklyRequest=null;
            weeklyCode.Clear();
        }

        private void CloseWeekly()
        {
            StopLoad();
            weeklyOpen=false;
            weeklyError=null;
            briefing=null;
        }

        private void HandleWeekly()
        {
            bool enter=Press(Key.Enter) || Press(Key.NumpadEnter);
            if (Press(Key.Escape) || Tap(WeekBack))
            {
                ReturnToPractice();
                return;
            }
            WeeklyScene scene=briefing ?? match?.Weekly;
            if (scene!=null)
            {
                enter |= Tap(WeekStart);
                bool resume=match!=null && !match.Finished;
                if (resume && (Press(Key.P) || enter)) { matchPaused=false; waitForRelease=true; }
                else if (enter || resume && (Press(Key.R) || Tap(WeekMiddle)))
                    StartMatch(scene.Field.Size,scene);
                return;
            }

            double now=Time.realtimeSinceStartupAsDouble;
            if (weeklyRequest!=null)
            {
                if (!weeklyRequest.IsCompleted && now<weeklyDeadline) return;
                if (now<weeklyDeadline && weeklyRequest.Status==TaskStatus.RanToCompletion)
                    briefing=weeklyRequest.Result;
                StopLoad();
                if (briefing==null) weeklyError="Δεν φορτώθηκε η άσκηση. Έλεγξε τη σύνδεση και πάρε νέο κωδικό από το PlayerX.";
                return;
            }
            if (Application.isEditor) return; // Automated Editor captures stay offline.
            if (weeklyCode.Count!=0 && now>=weeklyDeadline)
            {
                weeklyCode.Clear();
                weeklyError="Ο χρόνος έληξε. Πάρε νέο κωδικό από το PlayerX.";
            }
            if (Press(Key.Backspace) || Tap(DeleteDigit)) { weeklyCode.Back(); return; }
            if (Tap(PasteDigits) || Press(Key.V) && Keyboard.current.ctrlKey.isPressed)
            {
                bool accepted;
                try { accepted=weeklyCode.Paste(GUIUtility.systemCopyBuffer); }
                catch (System.Exception) { accepted=false; }
                if (accepted)
                {
                    weeklyDeadline=now+300;
                    weeklyError=null;
                }
                else weeklyError="Δεν έγινε επικόλληση. Βάλε 16 ψηφία από 0 έως 9 και από A έως F.";
                return;
            }
            if ((enter || Tap(LoadScene)) && weeklyCode.Ready)
            {
                weeklyCancel=new CancellationTokenSource();
                weeklyCancel.CancelAfter(8000);
                weeklyDeadline=now+8;
                weeklyRequest=weeklyCode.Submit(weeklyCancel.Token);
                return;
            }
            for (int i=0;i<Hex.Length;i++)
            {
                if (!Press(WeeklyKeys[i]) && !(i<10 && Press(NumKeys[i])) && !Tap(Digit(i))) continue;
                if (weeklyCode.Count==0) weeklyDeadline=now+300;
                weeklyError=null;
                weeklyCode.Enter(Hex[i]);
                return;
            }
        }

        private void DrawWeekly()
        {
            const int dark=0x091315,card=0x1b2d30,lime=Ground.Lime,white=Ground.White,muted=0xb6ccc9;
            weeklyLabel ??= new GUIStyle(matchText) { wordWrap=true,richText=false,clipping=TextClipping.Clip };
            void Fill(Rect area,int colour,int alpha=255)
            {
                GUI.color=new Color32((byte)(colour>>16),(byte)(colour>>8),(byte)colour,(byte)alpha);
                GUI.DrawTexture(area,Texture2D.whiteTexture);
                GUI.color=Color.white;
            }
            void Label(Rect area,string value,int size,int colour=white,bool left=false)
            {
                weeklyLabel.alignment=left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                weeklyLabel.normal.textColor=new Color32((byte)(colour>>16),(byte)(colour>>8),(byte)colour,255);
                weeklyLabel.fontSize=size;
                var content=new GUIContent(value);
                while (weeklyLabel.fontSize>13 && weeklyLabel.CalcHeight(content,area.width)>area.height)
                    --weeklyLabel.fontSize;
                GUI.Label(area,content,weeklyLabel);
            }
            void Button(Rect area,string value,bool accent=false,bool disabled=false)
            {
                Fill(area,accent ? lime : card);
                Label(area,value,17,accent ? dark : disabled ? 0x9ab3ad : white);
            }
            Fill(new Rect(0,0,MatchWidth,MatchHeight),dark,209);
            Fill(Panel(0,0,792,388),dark);
            Fill(Panel(0,0,792,4),lime);
            Button(WeekBack,"Πίσω   Esc");

            var scene=briefing ?? match?.Weekly;
            if (scene==null)
            {
                Label(Panel(24,13,744,33),"PLAYERX    /    Άσκηση εβδομάδας",22,lime);
                if (weeklyRequest!=null || Application.isEditor)
                {
                    Label(Panel(30,126,732,82),Application.isEditor ?
                        "Η σύνδεση με το PlayerX είναι διαθέσιμη στο εγκατεστημένο παιχνίδι." :
                        "Φορτώνουμε την άσκησή σου…",21);
                    return;
                }
                Label(Panel(24,48,744,41),weeklyError ??
                    "Βάλε τον κωδικό μιας χρήσης από το PlayerX. Ισχύει για 5 λεπτά.",16,
                    weeklyError==null ? muted : 0xffc674);
                for (int i=0;i<16;i++)
                {
                    var r=Panel(112+i*31+i/4*14,94,23,36);
                    Fill(r,i==weeklyCode.Count ? lime : card);
                    if (i<weeklyCode.Count) Label(r,"•",23);
                    Button(Digit(i),Hex[i].ToString());
                }
                Label(Panel(652,94,91,36),weeklyCode.Count+" / 16",16,muted);
                Button(DeleteDigit,"Σβήσε ψηφίο");
                Button(PasteDigits,"Επικόλληση");
                Button(LoadScene,"Φόρτωση   Enter",weeklyCode.Ready,!weeklyCode.Ready);
                return;
            }

            string role=scene.Role switch {
                FormatRole.Keeper => "Τερματοφύλακας", FormatRole.Back => "Αμυντικός",
                FormatRole.Midfield => "Μέσος", _ => "Επιθετικός"
            };
            bool replay=match?.Finished==true;
            string state=match==null ? "Άσκηση εβδομάδας" :
                (replay ? "Μπράβο, ολοκλήρωσες την άσκηση!" : "Παύση")+$"    {match.Home} – {match.Away}";
            int size=scene.Field.Size;
            Label(Panel(24,10,518,43),state,21,lime,true);
            Label(Panel(548,10,220,43),$"{scene.Monday:dd.MM.yyyy}  ·  {size}v{size}",16,muted);
            var pitch=Panel(24,65,278,175);
            Fill(pitch,0x114036);
            Fill(new Rect(pitch.center.x,pitch.y,1,pitch.height),muted);
            for (int side=0;side<2;side++)
                Fill(new Rect(pitch.x+side*(pitch.width-3),pitch.center.y-17,3,34),white);
            Rect Marker(int index,float radius)
            {
                Point p=scene.At(index);
                return new Rect(pitch.x+pitch.width*p.X/scene.Field.Length-radius,
                    pitch.y+pitch.height*p.Y/scene.Field.Width-radius,radius*2,radius*2);
            }
            for (int i=0;i<2*size;i++) Fill(Marker(i,5),i<size ? 0xff405d : 0x569bff);
            Fill(Marker(scene.Controlled,9),lime);
            Fill(Marker(scene.Controlled,5),0xff405d);
            Rect ball=Marker(scene.Owner,4);
            ball.x+=scene.Owner<size ? 7 : -7;
            Fill(ball,white);
            Label(Panel(24,249,278,44),$"Εσύ   #{scene.Controlled+1}   ·   {role}",16,lime);
            Label(Panel(326,54,442,75),scene.Title,23,white,true);
            Label(Panel(326,132,442,117),scene.Objective,17,white,true);
            Label(Panel(326,249,442,44),scene.Role==FormatRole.Keeper ?
                "Κινήσου στη γραμμή. Μετά την απόκρουση, διάλεξε πάσα ή διώξε." :
                "Κράτησε τη θέση σου. Όταν έχεις χώρο, ζήτησε πάσα από τον συμπαίκτη σου.",15,muted,true);
            if (match==null) Label(WeekMiddle,"3 λεπτά   ·   Ερυθροί",15,muted);
            else if (!replay) Button(WeekMiddle,"Από την αρχή   R");
            Button(WeekStart,match==null ? "Έναρξη    Enter" : replay ? "Ξανά    Enter" : "Συνέχεια    P",true);
        }
    }
}
