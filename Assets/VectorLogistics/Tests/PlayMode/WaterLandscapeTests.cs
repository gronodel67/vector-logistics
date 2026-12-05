using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using VectorLogistics.Runtime;

namespace VectorLogistics.Tests
{
    public sealed class WaterLandscapeTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void WetChannelExtendsThroughBothBordersAndLakeStaysStill(bool alongX)
        {
            float Corner(int x,int z)
            {
                int across=alongX?z:x,progress=alongX?x:z;
                int center=52+progress/16;
                if(Mathf.Abs(across-center)<=2)return .12f;
                if(Mathf.Abs(x-91)<=5&&Mathf.Abs(z-91)<=5)return .25f;
                return 2;
            }

            new WaterLandscape(20261101,Corner).Build((x,z)=>Color.white,(x,z)=>Vector3.up,out var backdrop,out var water);
            try
            {
                var positions=water.vertices;
                var fields=new List<Vector4>();
                water.GetUVs(0,fields);
                Assert.That(water.vertexCount,Is.LessThan(6000));
                for(int direction=-1;direction<=1;direction+=2)
                {
                    float edge=direction<0?-2:510;
                    int[] offsets={0,8,20,38,62,94,136,190,260,350,470,620,760,940};
                    foreach(int offset in offsets)
                    {
                        float line=edge+direction*offset;
                        var wet=positions.Select((p,i)=>(position:p,field:fields[i]))
                        .Where(item=>Mathf.Abs((alongX?item.position.x:item.position.z)-line)<.001f&&item.field.z>.1f&&item.field.w==1)
                            .ToArray();
                        Assert.That(wet.Length,Is.EqualTo(5),$"Five wet grid corners at {line}");
                        Assert.That(wet.All(item=>item.field.w==1&&item.position.y==WaterLandscape.Level),Is.True);
                    }
                }
                Assert.That(fields.Any(field=>field.w==0&&field.z>.55f),Is.True);
                Assert.That(water.bounds.size.x,Is.GreaterThan(alongX?2300:100));
            }
            finally
            {
                Object.DestroyImmediate(backdrop);
                Object.DestroyImmediate(water);
            }
        }

        [Test]
        public void DryEdgesMatchTheMapAndHaveRepeatableMountainsAndClosedBasins()
        {
            var meshes=new List<Mesh>();
            try
            {
                Mesh Build(uint seed,out Mesh water)
                {
                    new WaterLandscape(seed,(_,__)=>2).Build((_,__)=>Color.white,(_,__)=>Vector3.up,out var land,out water);
                    meshes.Add(land);meshes.Add(water);
                    return land;
                }

                var first=Build(20261101,out var water);
                var points=first.vertices;
                var same=Build(20261101,out _);
                var other=Build(20261106,out _);
                Assert.That(same.vertices,Is.EqualTo(points));
                Assert.That(other.vertices,Is.Not.EqualTo(points));
                Assert.That(points.Count(p=>p.x>=-2&&p.x<=510&&p.z>=-2&&p.z<=510),Is.EqualTo(4*128));
                Assert.That(points.Where(p=>p.x>=-2&&p.x<=510&&p.z>=-2&&p.z<=510).All(p=>p.y==2),Is.True);
                Assert.That(points.Max(p=>p.y),Is.GreaterThan(20));
                Assert.That(water.vertexCount,Is.Positive);
                var fields=new List<Vector4>();
                water.GetUVs(0,fields);
                Assert.That(fields.All(p=>p.w==0),Is.True);
                Assert.That(water.vertices.All(p=>p.x<-2||p.x>510||p.z<-2||p.z>510),Is.True);
            }
            finally { foreach(var mesh in meshes)Object.DestroyImmediate(mesh); }
        }
    }
}
