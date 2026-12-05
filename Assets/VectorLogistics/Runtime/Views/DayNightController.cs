using UnityEngine;
using UnityEngine.Rendering;

namespace VectorLogistics.Runtime
{
    public sealed class DayNightController : MonoBehaviour
    {
        private DayNightProfile profile;
        private Light sun;
        private Camera view;
        private static readonly int NightId=Shader.PropertyToID("_VLNight");
        private static readonly int AmbientId=Shader.PropertyToID("_VLAmbient");
        private static readonly int WeatherId=Shader.PropertyToID("_VLWeather");
        public double Phase {get;private set;}
        public Light Sun=>sun;
        public void Initialize(DayNightProfile data,Light main,Camera camera)
        {
            profile=data;sun=main;view=camera;
            if(profile==null)throw new System.InvalidOperationException("DayNightProfile is missing");
            Apply(14.0/24);
        }
        public void Apply(double phase,WeatherFrame weather=default,bool detailed=false,bool waterRipples=true)
        {
            Phase=phase;float day=DayNightProfile.Daylight(phase);float twilight=4*day*(1-day);
            sun.transform.rotation=Quaternion.Euler((float)(phase*360-90),-32,0);
            sun.intensity=profile.DayIntensity*day;
            sun.color=Color.Lerp(profile.DaySun,profile.TwilightSun,twilight);
            var ambient=Color.Lerp(profile.NightAmbient,profile.DayAmbient,day);
            var sky=Color.Lerp(Color.Lerp(profile.NightSky,profile.DaySky,day),profile.TwilightSky,twilight*.38f);
            float overcast=Mathf.Max(weather.Rain*.66f,weather.Snow*.48f);
            overcast=Mathf.Max(overcast,weather.Storm);
            sun.intensity*=1-overcast*.41f;
            sun.color=Color.Lerp(sun.color,sun.color*new Color(.68f,.82f,1),weather.Storm*.76f);
            sun.intensity+=weather.Flash*.075f;
            ambient=Color.Lerp(ambient,ambient*new Color(.66f,.77f,.88f),overcast);
            ambient+=new Color(.037f,.052f,.073f,0)*weather.Flash;
            var cloud=Color.Lerp(new Color(.20f,.26f,.34f),new Color(.52f,.61f,.69f),day);
            sky=Color.Lerp(sky,cloud,overcast*.77f);
            sky+=new Color(.050f,.064f,.080f,0)*weather.Flash;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=ambient;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogColor=sky;
            RenderSettings.fogStartDistance=Mathf.Lerp(240,detailed?72:113,overcast);
            RenderSettings.fogEndDistance=Mathf.Lerp(680,detailed?352:440,overcast);
            view.backgroundColor=sky;Shader.SetGlobalFloat(NightId,1-day);Shader.SetGlobalColor(AmbientId,ambient);
            Shader.SetGlobalVector(WeatherId,new Vector4(weather.Rain,weather.Snow,weather.Storm,detailed&&waterRipples?1:0));
        }
    }
}
