using System;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class OverlapEquivalenceTests
    {
        private static bool Reference(PresentationTraffic.Box a,PresentationTraffic.Box b,float margin)
        {
            if(a.Top<=b.Bottom+.01f||b.Top<=a.Bottom+.01f)return false;
            var d=b.Center-a.Center;
            if(a.Yaw==0&&b.Yaw==0)return Mathf.Abs(d.x)<a.Half.x+b.Half.x+margin&&Mathf.Abs(d.y)<a.Half.y+b.Half.y+margin;
            var r=a.Right;var f=a.Forward;var br=b.Right;var bf=b.Forward;
            bool Axis(Vector2 axis)=>Mathf.Abs(Vector2.Dot(d,axis))<Mathf.Abs(Vector2.Dot(r,axis))*a.Half.x+Mathf.Abs(Vector2.Dot(f,axis))*a.Half.y+Mathf.Abs(Vector2.Dot(br,axis))*b.Half.x+Mathf.Abs(Vector2.Dot(bf,axis))*b.Half.y+margin;
            return Axis(r)&&Axis(f)&&Axis(br)&&Axis(bf);
        }
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void OptimizedOverlapMatchesAllFourAxesIncludingTangentMargins(int kind)
        {
            var random=new System.Random(84763+kind);var margins=new[]{0f,.025f,.05f,.08f,.14f,1.6f};
            float Next(float low,float high)=>low+(float)random.NextDouble()*(high-low);
            for(int n=0;n<20000;n++)
            {
                float angle=n%4==0?90*(n%5):Next(-360,360);float otherAngle=n%3==0?180:Next(-360,360);
                var a=new PresentationTraffic.Box{Center=new Vector2(Next(-8,518),Next(-8,518)),Half=new Vector2(Next(.01f,12),Next(.01f,12)),Yaw=kind==1?0:angle,Bottom=Next(-1,5),Top=Next(6,12)};
                var b=new PresentationTraffic.Box{Center=a.Center+new Vector2(Next(-30,30),Next(-30,30)),Half=new Vector2(Next(.01f,12),Next(.01f,12)),Yaw=kind==0?0:otherAngle,Bottom=Next(-1,5),Top=Next(6,12)};
                if(n%7==0)b.Bottom=a.Top-.01f;
                float margin=margins[n%margins.Length];
                if(n%5==0)
                {
                    // Test both sides of a tangent world-axis projection too.
                    var right=a.Right;var forward=a.Forward;var br=b.Right;var bf=b.Forward;
                    float edge=Mathf.Abs(right.x)*a.Half.x+Mathf.Abs(forward.x)*a.Half.y+Mathf.Abs(br.x)*b.Half.x+Mathf.Abs(bf.x)*b.Half.y+margin;
                    b.Center=new Vector2(a.Center.x+edge+(n%3-1)*.00001f,a.Center.y);
                }
                Assert.That(a.Overlaps(b,margin),Is.EqualTo(Reference(a,b,margin)),"SAT pair "+n+", branch "+kind);
                Assert.That(b.Overlaps(a,margin),Is.EqualTo(Reference(b,a,margin)),"Reversed SAT pair "+n+", branch "+kind);
            }
        }
    }
}
