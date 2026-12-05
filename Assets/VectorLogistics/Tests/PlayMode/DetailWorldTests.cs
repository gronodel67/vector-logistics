using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VectorLogistics.Core;
using VectorLogistics.Runtime;
namespace VectorLogistics.Tests
{
    public sealed class DetailWorldTests
    {
        [UnityTest]public IEnumerator RotatedMapsKeepPickingAndCameraAboveGround()
        {
            yield return SceneManager.LoadSceneAsync("Assets/VectorLogistics/Scenes/Bootstrap.unity");yield return null;
            var host=Object.FindFirstObjectByType<GameHost>();
            foreach(uint seed in new[]{1u,2u,3u,4u,42u})
            {
                host.NewM0DiagnosticGame(seed);host.SetSpeed(0);var hash=host.Simulation.ComputeLogicalHash();
                Physics.SyncTransforms();
                for(int x=40;x<=120;x+=20)for(int z=30;z<=110;z+=20)
                {
                    var point=host.World.LocalPoint(new Vector3((x+.37f)*4-2,0,(z+.63f)*4-2));
                    var hits=Physics.RaycastAll(point+Vector3.up*200,Vector3.down,400);bool found=false;
                    foreach(var hit in hits)if(hit.collider is MeshCollider&&hit.collider.transform.IsChildOf(host.World.transform)){Assert.That(Mathf.Abs(host.World.GroundHeight(point)-hit.point.y),Is.LessThan(.01f));found=true;break;}
                    Assert.That(found,Is.True,"Terrain collider missing at probe");
                }
                foreach(var p in new[]{new CellPos(0,16),new CellPos(25,18),new CellPos(127,127),new CellPos(64,64)})Assert.That(host.World.CellAt(host.World.Position(p)),Is.EqualTo(p));
                int highest=0;for(int i=1;i<host.State.Cells.Length;i++)if(host.State.Cells[i].HeightDm>host.State.Cells[highest].HeightDm)highest=i;
                host.CameraController.Target=host.World.Position(new CellPos(highest%128,highest/128));host.CameraController.Distance=8;
                for(int yaw=0;yaw<360;yaw+=45){host.CameraController.Yaw=yaw;host.CameraController.Snap();var eye=Camera.main.transform.position;Assert.That(eye.y-host.World.GroundHeight(eye),Is.GreaterThanOrEqualTo(1.49f));}
                yield return null;Assert.That(host.Simulation.ComputeLogicalHash(),Is.EqualTo(hash));
            }
        }
    }
}
