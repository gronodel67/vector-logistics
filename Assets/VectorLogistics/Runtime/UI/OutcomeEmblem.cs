using UnityEngine;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    // Single UI mesh for the emblem, instrument marks and the small burst.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class OutcomeEmblem : MaskableGraphic
    {
        private static readonly Vector2[] Shield={new Vector2(0,35),new Vector2(13,29),new Vector2(29,25),
            new Vector2(29,3),new Vector2(25,-12),new Vector2(14,-24),new Vector2(0,-32),
            new Vector2(-14,-24),new Vector2(-25,-12),new Vector2(-29,3),new Vector2(-29,25),new Vector2(-13,29),new Vector2(0,35)};
        private static readonly Vector2[] Diamond={new Vector2(0,35),new Vector2(35,0),new Vector2(0,-35),new Vector2(-35,0),new Vector2(0,35)};
        private bool won;
        private float reveal=1,age=1;

        public void Initialize(bool victory,Color accent){won=victory;color=accent;raycastTarget=false;}
        public void Reveal(float fraction,float lifetime){reveal=fraction;age=lifetime;SetVerticesDirty();}

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect=rectTransform.rect;
            if(rect.width<=0||rect.height<=0)return;
            var center=rect.center;
            float unit=Mathf.Min(rect.height/153f,rect.width/300f);
            float scale=unit*Mathf.Lerp(.81f,1,reveal);
            float light=.82f+.18f*(1-age);
            Color Tint(float alpha)=>new Color(color.r,color.g,color.b,alpha*reveal);
            Vector2 P(float x,float y)=>center+new Vector2(x,y)*scale;
            Vector2 Polar(float radius,float degrees)
            {
                float a=degrees*Mathf.Deg2Rad;
                return P(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius);
            }
            void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color inner,Color outer)
            {
                int i=mesh.currentVertCount;
                mesh.AddVert(a,inner,Vector2.zero);mesh.AddVert(b,inner,Vector2.zero);
                mesh.AddVert(c,outer,Vector2.zero);mesh.AddVert(d,outer,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i+2,i+3,i);
            }
            void Line(Vector2 a,Vector2 b,float width,float opacity)
            {
                var delta=b-a;
                var normal=new Vector2(-delta.y,delta.x).normalized*(width*scale*.5f);
                Quad(a-normal,b-normal,b+normal,a+normal,Tint(opacity),Tint(opacity));
            }
            void Ring(float inner,float outer,float start,float sweep,Color a,Color b,int segments)
            {
                for(int i=0;i<segments;i++)
                {
                    float from=start+sweep*i/segments,to=start+sweep*(i+1)/segments;
                    Quad(Polar(inner,from),Polar(inner,to),Polar(outer,to),Polar(outer,from),a,b);
                }
            }
            void Dot(Vector2 at,float radius,float opacity)
            {
                var d=new Vector2(radius,radius)*scale;
                Quad(at-Vector2.right*d.x,at+Vector2.down*d.y,at+Vector2.right*d.x,at+Vector2.up*d.y,Tint(opacity),Tint(opacity));
            }

            Ring(0,30,0,360,Tint(.25f*light),Tint(.18f*light),40);
            Ring(30,60,0,360,Tint(.18f*light),Tint(.05f),40);
            Ring(60,91,0,360,Tint(.05f),Tint(0),40);
            Ring(55,56.4f,0,360,Tint(.22f),Tint(.22f),48);
            Ring(64,65.4f,0,360,Tint(.17f),Tint(.17f),48);
            float sweep=Mathf.Max(1,reveal*113);
            Ring(63.8f,66.3f,19,sweep,Tint(.9f),Tint(.48f),28);
            Ring(63.8f,66.3f,197,sweep,Tint(.76f),Tint(.43f),28);
            Ring(54.5f,56.3f,132,reveal*68,Tint(.55f),Tint(.27f),20);
            Ring(54.5f,56.3f,297,reveal*53,Tint(.48f),Tint(.23f),20);
            for(int i=0;i<4;i++)Line(Polar(60,i*90),Polar(73,i*90),1.6f,.8f);
            Dot(Polar(65,19+sweep),3.6f,.92f);Dot(Polar(55,132+reveal*68),2.4f,.76f);

            Vector2[] mark=won?Shield:Diamond;
            for(int i=1;i<mark.Length;i++)
            {
                var a=P(mark[i-1].x,mark[i-1].y);var b=P(mark[i].x,mark[i].y);
                Line(a,b,9,.10f);Line(a,b,4,.96f);Dot(b,1.8f,.94f);
            }
            if(won)
            {
                Line(P(-13,0),P(-4,-10),5.5f,1);Line(P(-4,-10),P(15,11),5.5f,1);Dot(P(-4,-10),2.6f,1);
            }
            else
            {
                Line(P(0,14),P(0,-3),5.5f,1);Dot(P(0,-13),3.8f,1);
            }
            for(int side=-1;side<=1;side+=2)
            {
                Line(P(side*101,-28),P(side*128,-1),1.2f,.26f);
                Line(P(side*94,0),P(side*126,32),1.2f,.17f);
                Line(P(side*120,-37),P(side*137,-20),1.1f,.18f);
                Dot(P(side*108,-11),1.65f,.52f);Dot(P(side*141,11),1.35f,.37f);
                float burst=Mathf.Sin(Mathf.PI*age)*(won?1:.62f);
                for(int i=0;i<5;i++)
                    if(age<1)Dot(P(side*(71+i*10+age*17),-29+i*14+age*9),1.2f+(i%2)*.5f,burst*.8f);
            }
        }
    }
}
