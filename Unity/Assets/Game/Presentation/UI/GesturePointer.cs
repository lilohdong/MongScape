using Mongscape.Domain;
using UnityEngine;
namespace Mongscape.Presentation
{
    // One interaction pass per visible screen; leaving a target cancels dwell in the same repaint.
    public static class GesturePointer
    {
        private static readonly GestureDwell dwell=new GestureDwell();
        private static readonly HandMenuPointer hand=new HandMenuPointer();
        public static Vector2 Position {get;private set;}
        public static bool Visible=>hand.Visible;
        // The wrist landmark of the pointing hand (15 left, 16 right), -1 while no hand points; the camera corner lights its arm.
        public static int Hand=>hand.Visible?hand.Hand:-1;
        // The cursor's colour; the pointing arm in the camera corner glows in the same colour (owner 2026-12-03).
        public static readonly Color CursorColor=new Color(.22f,1,.65f,.95f);
        // Hand pointing is on for this screen (the setting is on and the menu camera runs); hints follow it.
        public static bool Enabled {get;set;}=true;
        // Screen hints: the hand part only while hand pointing is on, then the keys.
        public static string Hint(string keys)=>Enabled?"손으로 버튼을 잠시 가리키거나 "+keys:keys;
        private static bool hovered;
        private static string target;
        private static Rect targetRect;
        // A held button stays the target while the cursor wobbles just past its edge (a margin) or leaves it for a moment
        // (the dwell's own .25 s gap), so jitter at the edge no longer restarts the 1.2 s hold.
        private const float StickyMargin=14f;
        private const double StickySeconds=.25;
        private static double lastHover=-10;
        public static void Feed(PoseFrame frame,bool valid,double now)
        {
            int previousHand=hand.Hand;
            hand.Feed(frame,valid,now);
            Position=new Vector2(hand.X*1280,hand.Y*720);
            if(!Visible || previousHand!=hand.Hand){dwell.Reset();target=null;}
        }
        public static void BeginPass(){if(Event.current.type==EventType.Repaint)hovered=false;}
        public static bool Activate(Rect rect,string id,double seconds=GestureDwell.ClickSeconds)
        {
            if(Event.current.type!=EventType.Repaint || !GUI.enabled || hovered)return false;
            return Dwell(rect,id,seconds);
        }
        // The same hold outside an IMGUI pass (from Update after Feed, one button set a frame): for a screen drawn over the
        // HUD, so its buttons do not depend on the order of the IMGUI passes (the tutorial's end screen). The IMGUI pass's
        // Draw then outlines the held button and shows the ring.
        // seconds: the hold of this button (the calibration screen's 돌아가기 holds longer, CalibrationGate.LeaveSeconds).
        public static bool Dwell(Rect rect,string id,double seconds=GestureDwell.ClickSeconds)
        {
            if(!Visible)return false;
            double now=Time.realtimeSinceStartupAsDouble;
            bool held=target==id&&targetRect==rect&&now-lastHover<=StickySeconds;
            var area=held?new Rect(rect.x-StickyMargin,rect.y-StickyMargin,rect.width+2*StickyMargin,rect.height+2*StickyMargin):rect;
            if(!area.Contains(Position))return false;
            hovered=true;lastHover=now;
            if(target!=id || targetRect!=rect){dwell.Reset();target=id;targetRect=rect;}
            return dwell.Tick(id,now,true,seconds);
        }
        public static void Draw()
        {
            if(Event.current.type!=EventType.Repaint)return;
            // Off every button: keep the target through a short gap, then let it go.
            if(!hovered&&Time.realtimeSinceStartupAsDouble-lastHover>StickySeconds){dwell.Reset();target=null;}
            if(!Visible)return;
            var old=GUI.color;
            GUI.color=CursorColor;
            // Held this frame by an IMGUI pass or by Dwell from Update.
            if(target!=null&&(hovered||Time.realtimeSinceStartupAsDouble-lastHover<.1))
            {
                var r=targetRect;
                GUI.DrawTexture(new Rect(r.x,r.y,r.width,3),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.x,r.yMax-3,r.width,3),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.x,r.y,3,r.height),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(r.xMax-3,r.y,3,r.height),Texture2D.whiteTexture);
            }
            GUI.DrawTexture(new Rect(Position.x-6,Position.y-6,12,12),Texture2D.whiteTexture);
            for(int i=0;i<16;i++)
            {
                float angle=i*Mathf.PI/8-Mathf.PI*.5f;
                GUI.color=new Color(CursorColor.r,CursorColor.g,CursorColor.b,i<dwell.Progress*16?1:.2f);
                GUI.DrawTexture(new Rect(Position.x+Mathf.Cos(angle)*20-2,Position.y+Mathf.Sin(angle)*20-2,4,4),Texture2D.whiteTexture);
            }
            GUI.color=old;
        }
        public static void Reset(){hand.Reset();dwell.Reset();target=null;hovered=false;lastHover=-10;}
    }
}
