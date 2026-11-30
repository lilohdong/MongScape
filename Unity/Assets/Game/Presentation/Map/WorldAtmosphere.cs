using UnityEngine;
using Mongscape.Domain;

namespace Mongscape.Presentation
{
    public sealed class WorldAtmosphere : MonoBehaviour
    {
        public Light Fill;
        public Transform Moon;
        private Camera output;
        // The prison blackout (PrisonSearchView): 0 normal, 1 lights out. Scales the ambient and the fill light on output only,
        // so the usual blending toward each map's values carries on underneath.
        public static float Dim;
        private Color ambientBase, fogBase; private float fillBase; private bool started;
        public static Light ManagedFill { get; private set; }
        private UnityEngine.Rendering.SphericalHarmonicsL2 probeBefore; private bool probeDimmed;
        private void Awake() { output=GetComponent<Camera>(); ManagedFill=Fill; }
        private void LateUpdate()
        {
            int sequence = Mathf.Max(0, Mathf.FloorToInt(transform.position.z / 24f));
            int type = RouteSurface.TypeAt(sequence), next=RouteSurface.TypeAt(sequence+1);
            bool outdoor = RouteSurface.IsOutdoor(type);
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(16,24,transform.position.z-sequence*24));
            Color fog = Color.Lerp(Fog(type),Fog(next),blend);
            Color ambient=Color.Lerp(Ambient(type),Ambient(next),blend);
            float outdoorWeight=Mathf.Lerp(outdoor?1:0,RouteSurface.IsOutdoor(next)?1:0,blend);
            float cartWeight=Mathf.Lerp(type==1||type==2?1:0,next==1||next==2?1:0,blend);
            if(type==3&&(RouteSurface.ActivePlan?.Extended??false))
            {
                int previous=RouteSurface.TypeAt(Mathf.Max(0,sequence-1));
                float mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,18,transform.position.z-sequence*24));
                if(RouteSurface.IsOutdoor(next)){outdoorWeight=mix;fog=Color.Lerp(Fog(0),Fog(next),mix);ambient=Color.Lerp(Ambient(0),Ambient(next),mix);}
                else if(RouteSurface.IsOutdoor(previous)){outdoorWeight=1-mix;fog=Color.Lerp(Fog(previous),Fog(0),mix);ambient=Color.Lerp(Ambient(previous),Ambient(0),mix);}
            }
            float t = 1-Mathf.Exp(-Time.deltaTime*1.6f);
            bool extended=RouteSurface.ActivePlan!=null&&RouteSurface.ActivePlan.Extended;
            RenderSettings.fogMode=extended?FogMode.Linear:FogMode.Exponential;
            if(extended){RenderSettings.fogStartDistance=36;RenderSettings.fogEndDistance=68;}
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity,Mathf.Lerp(Mathf.Lerp(.035f,.023f,cartWeight),.014f,outdoorWeight),t);
            if(!started){ambientBase=RenderSettings.ambientLight;fogBase=RenderSettings.fogColor;fillBase=Fill!=null?Fill.intensity:0;started=true;}
            ambientBase = Color.Lerp(ambientBase,ambient,t);
            float lit=1-Mathf.Clamp01(Dim)*.97f;
            RenderSettings.ambientLight = ambientBase*lit;
            // The fog is what the far corridor fades into: black too in the blackout.
            fogBase = Color.Lerp(fogBase,fog,t);
            RenderSettings.fogColor = fogBase*lit;
            // Lit surfaces read the ambient through the probe (SampleSH): dim it too while dark, give it back after.
            if(Dim>.001f){if(!probeDimmed){probeBefore=RenderSettings.ambientProbe;probeDimmed=true;}var sh=new UnityEngine.Rendering.SphericalHarmonicsL2();sh.AddAmbientLight(ambientBase*lit);RenderSettings.ambientProbe=sh;}
            else if(probeDimmed){RenderSettings.ambientProbe=probeBefore;probeDimmed=false;}
            if (Fill != null) { fillBase = Mathf.Lerp(fillBase,Mathf.Lerp(.55f,.50f,outdoorWeight),t); Fill.intensity = fillBase*lit; Fill.color = Color.Lerp(Fill.color,Color.Lerp(new Color(.72f,.79f,.92f),new Color(.42f,.57f,1),outdoorWeight),t); Fill.shadows=outdoor?LightShadows.Soft:LightShadows.None; }
            output.clearFlags=outdoorWeight>.05f?CameraClearFlags.Skybox:CameraClearFlags.SolidColor; output.backgroundColor=RenderSettings.fogColor;
            if(Moon!=null) Moon.gameObject.SetActive(outdoorWeight>.2f);
        }
        public static Color Fog(int type)=>RouteSurface.IsOutdoor(type)?new Color(.025f,.043f,.088f):type==1||type==2?new Color(.052f,.080f,.11f):RouteSurface.IsMine(type)?new Color(.11f,.07f,.045f):type==7?new Color(.09f,.035f,.026f):new Color(.055f,.085f,.12f);
        public static Color Ambient(int type)=>RouteSurface.IsOutdoor(type)?new Color(.20f,.25f,.38f):type==1||type==2?new Color(.23f,.29f,.38f):RouteSurface.IsMine(type)?new Color(.28f,.24f,.20f):new Color(.18f,.23f,.31f);
    }
}
