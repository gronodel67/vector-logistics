using UnityEngine;

namespace VectorLogistics.Runtime
{
    [CreateAssetMenu(menuName="Vector Logistics/Day night profile")]
    public sealed class DayNightProfile : ScriptableObject
    {
        public Color DaySky=new Color(.608f,.71f,.737f);
        public Color NightSky=new Color(.065f,.105f,.16f);
        public Color TwilightSky=new Color(.52f,.365f,.34f);
        public Color DayAmbient=new Color(.55f,.62f,.64f);
        public Color NightAmbient=new Color(.22f,.29f,.39f);
        public Color DaySun=new Color(1,.98f,.95f);
        public Color TwilightSun=new Color(1,.57f,.32f);
        public float DayIntensity=1.1f;

        public static float Daylight(double phase)
        {
            float hour=(float)(phase*24);
            return Mathf.SmoothStep(0,1,Mathf.Clamp01((hour-5)/2))*Mathf.SmoothStep(0,1,Mathf.Clamp01((19-hour)/2));
        }
    }
}
