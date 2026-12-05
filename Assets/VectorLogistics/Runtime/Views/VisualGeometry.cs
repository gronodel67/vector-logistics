using UnityEngine;
namespace VectorLogistics.Runtime
{
    // Original mesh solids in metres. Decorative foundations <=22cm are walkable ground.
    public sealed class VisualGeometry:MonoBehaviour
    {
        public string ModelName;
        public Bounds[] Solids=new Bounds[0];
        public Bounds Body;
        public Bounds WorldBox(Bounds local)
        {
            var center=transform.TransformPoint(local.center);var ex=transform.TransformVector(new Vector3(local.extents.x,0,0));var ey=transform.TransformVector(new Vector3(0,local.extents.y,0));var ez=transform.TransformVector(new Vector3(0,0,local.extents.z));
            return new Bounds(center,new Vector3(Mathf.Abs(ex.x)+Mathf.Abs(ey.x)+Mathf.Abs(ez.x),Mathf.Abs(ex.y)+Mathf.Abs(ey.y)+Mathf.Abs(ez.y),Mathf.Abs(ex.z)+Mathf.Abs(ey.z)+Mathf.Abs(ez.z))*2);
        }
    }
}
