using System;
using Mongscape.Application;
using UnityEngine;
namespace Mongscape.Presentation
{
    // The face account as the login gate, sign-up and capture screens see it; implemented by the bootstrap.
    public interface IIdentityData
    {
        bool IdentityBusy {get;}
        bool SignedIn {get;}
        string IdentityMessage {get;}
        Texture Portrait {get;}
        // Account server check for the login gate: ServerProblem is empty when it answered, otherwise the reason.
        bool ServerChecking {get;}
        string ServerProblem {get;}
        // Shown on the login gate after an expired member session; empty otherwise.
        string LoginNotice {get;}
        void CheckServer();
        // done(available, reason) once the server answered.
        void CheckNickname(string name,Action<bool,string> done);
        // done(true) once the face signed in as a member; false keeps the screen for another try.
        void FaceLogin(Action<bool> done);
        void FaceEnroll(string nickname,AccountSettings settings,Action<bool> done);
        void FaceLogout(bool delete);
        // 내 정보 (members). done(ok, reason) once the server answered; a taken nickname gives its reason.
        void SaveMemberProfile(string nickname,AccountSettings settings,Action<bool,string> done);
        // Totals for 내 정보; null without a member.
        void MemberStats(Action<StatsReply> done);
        // 회원 랭킹: the server board for one play style (the member's own row in "me" when signed in).
        void MemberLeaderboard(Mongscape.Domain.PlayStyle mode,bool today,Action<LeaderboardReply> done);
        // The board of one judging (easy runs rank apart).
        void MemberLeaderboard(Mongscape.Domain.PlayStyle mode,bool today,Mongscape.Domain.Judging judging,Action<LeaderboardReply> done);
        // Deletes the account on the server and returns to a guest.
        void DeleteAccount(Action<bool,string> done);
    }
    // Face capture step shared by face login and sign-up: camera with the face guide, one capture button and back.
    internal sealed class IdentityScreen
    {
        private readonly HudSkin skin;
        private GUIStyle paragraph,notice;
        // Auto-press after the face stays in the oval; restarts when the screen (login or sign-up) changes or was hidden.
        private readonly Mongscape.Domain.FaceAutoCapture auto=new Mongscape.Domain.FaceAutoCapture();
        private string autoAction;
        private double autoDrawn=-10;
        public IdentityScreen(HudSkin skin){this.skin=skin;}
        public void Draw(IHudData data,IIdentityData identity,string heading,string guide,string action,Action capture,Action back)
        {
            paragraph??=new GUIStyle(skin.Style(20,FontStyle.Normal)){wordWrap=true};
            notice??=new GUIStyle(skin.Style(17,FontStyle.Normal)){wordWrap=true};
            // Same wooden panel and gold heading as the setup and sign-up screens.
            skin.Card(new Rect(0,0,1280,720),Palette.A(Palette.Ground,.9f));
            skin.Panel(new Rect(40,40,1200,640),.97f);
            GUI.color=Palette.Gold;GUI.Label(new Rect(80,58,950,56),heading,skin.Style(36,FontStyle.Bold));GUI.color=Color.white;
            // Video only: no body skeleton or pose status here, just a fixed face guide. Hand pointing still runs.
            var view=PosePreview.Draw(skin,new Rect(80,130,560,400),data,showStatus:false,drawSkeleton:false);
            bool ready=!identity.IdentityBusy&&data.CameraDetected;
            if(Event.current.type==EventType.Repaint)
            {
                double now=Time.realtimeSinceStartupAsDouble;
                if(autoAction!=action||now-autoDrawn>.5){auto.Reset();autoAction=action;}
                autoDrawn=now;
                if(auto.Tick(view.width>0&&Mongscape.Domain.FaceAutoCapture.FaceInOval(data.PoseFrame,now),ready,now))capture?.Invoke();
            }
            if(view.width>0)DrawFaceGuide(view,identity.IdentityBusy,(float)auto.Progress);
            GUI.Label(new Rect(680,140,510,160),guide,paragraph);
            GUI.color=Palette.Sand;GUI.Label(new Rect(680,305,510,90),"간편 얼굴 로그인입니다.\n사진과 영상 위조를 차단하는 보안 인증 기능은 포함하지 않습니다.",notice);GUI.color=Color.white;
            // Without a webcam there is nothing to capture.
            GUI.enabled=ready;
            if(skin.PrimaryButton(new Rect(680,420,500,64),action)||Enter())capture?.Invoke();
            GUI.enabled=true;
            GUI.color=new Color(1,1,1,.75f);GUI.Label(new Rect(80,548,560,32),GesturePointer.Hint("Enter를 누르세요."),skin.Style(17,FontStyle.Normal));GUI.color=Color.white;
            GUI.color=Palette.MeNote;GUI.Label(new Rect(80,590,900,60),identity.IdentityMessage,notice);GUI.color=Color.white;
            GUI.enabled=!identity.IdentityBusy;
            if(skin.FlatButton(new Rect(1030,604,150,46),"뒤로",false))back?.Invoke();
            GUI.enabled=true;
        }
        // Enter (or keypad Enter) presses the screen's main button.
        internal static bool Enter()
        {
            var e=Event.current;
            if(!GUI.enabled||e.type!=EventType.KeyDown||(e.keyCode!=KeyCode.Return&&e.keyCode!=KeyCode.KeypadEnter))return false;
            e.Use();return true;
        }
        private static readonly Color GuideIdle=new Color(1f,1f,1f,.85f),Shade=Color.black,FaceHeld=new Color(.22f,1,.65f,1);
        // Fixed oval face guide over the video: solid black outside (the wide webcam shows bystanders), dotted outline, hint below. Repaint only.
        private void DrawFaceGuide(Rect view,bool busy,float progress)
        {
            if(Event.current.type!=EventType.Repaint)return;
            float h=view.height*Mongscape.Domain.FaceAutoCapture.OvalHeight,w=h*Mongscape.Domain.FaceAutoCapture.OvalWidthToHeight,cx=view.center.x,cy=view.center.y,top=cy-h*.5f,bottom=cy+h*.5f;
            var white=Texture2D.whiteTexture;
            GUI.color=Shade;
            GUI.DrawTexture(new Rect(view.x,view.y,view.width,top-view.y),white);
            GUI.DrawTexture(new Rect(view.x,bottom,view.width,view.yMax-bottom),white);
            // 3px rows left and right of the oval; rows tile exactly so the shade never doubles.
            for(float y=top;y<bottom;y+=3)
            {
                float rh=Mathf.Min(3,bottom-y),dy=(y+rh*.5f-cy)/(h*.5f),half=w*.5f*Mathf.Sqrt(Mathf.Max(0,1-dy*dy));
                GUI.DrawTexture(new Rect(view.x,y,cx-half-view.x,rh),white);
                GUI.DrawTexture(new Rect(cx+half,y,view.xMax-cx-half,rh),white);
            }
            for(int i=0;i<160;i++)
            {
                // The outline fills green clockwise from the top while the face holds still in the oval.
                GUI.color=busy?Palette.Gold:i<progress*160?FaceHeld:GuideIdle;
                float a=i*Mathf.PI*2f/160f-Mathf.PI*.5f;
                GUI.DrawTexture(new Rect(cx+Mathf.Cos(a)*w*.5f-2.5f,cy+Mathf.Sin(a)*h*.5f-2.5f,5,5),white);
            }
            GUI.color=busy?Palette.Gold:Color.white;
            GUI.Label(new Rect(view.x,bottom+8,view.width,30),busy||progress>0?"가만히 계세요":"틀 안에 얼굴을 맞춰 주세요",skin.Centered(22,FontStyle.Bold));
            GUI.color=Color.white;
        }
    }
}
