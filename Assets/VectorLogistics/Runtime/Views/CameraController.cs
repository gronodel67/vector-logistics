using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
namespace VectorLogistics.Runtime
{
    public sealed class CameraController : MonoBehaviour
    {
        internal enum DragResult { None,Grab,Tap }
        public Vector3 Target=new Vector3(48,2,72);
        public float Distance=110,Yaw,MapLimit=508;
        internal float Pitch=45;
        public bool ReducedMotion;
        public InputActionAsset Controls;
        public bool InputBlocked;
        public System.Func<Vector3,float> GroundSampler;
        private static readonly Vector3[] GroundProbes={Vector3.right,Vector3.left,Vector3.forward,Vector3.back};
        private Vector3 viewTarget,velocity;
        private float viewYaw,viewDistance,yawVelocity,distanceVelocity;
        private Camera viewCamera;
        private Vector2 dragStart,lastDragPoint;
        private Plane dragPlane;
        private bool dragPending,dragging;
        private int snapFrame=-1;
        public void Center(Vector3 position) {Target=new Vector3(position.x,position.y,position.z);}
        private void Awake(){viewCamera=GetComponent<Camera>();}
        private void LateUpdate()
        {
            if(Time.frameCount==snapFrame)return;
            var mouse=Mouse.current;float dt=Mathf.Min(Time.unscaledDeltaTime,0.1f);
            bool inputFocused=EventSystem.current!=null && EventSystem.current.currentSelectedGameObject!=null && EventSystem.current.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>()!=null;
            bool overUi=EventSystem.current!=null && EventSystem.current.IsPointerOverGameObject();
            if(!inputFocused&&!InputBlocked&&!dragPending&&Application.isFocused)
            {
                var pan=Controls?.FindAction("Pan")?.ReadValue<Vector2>()??Vector2.zero;
                Target+=Quaternion.Euler(0,Yaw,0)*Vector3.ClampMagnitude(new Vector3(pan.x,0,pan.y),1)*(Distance*0.6f*dt);
                Yaw+=(Controls?.FindAction("Rotate")?.ReadValue<float>()??0)*70*dt;
                int zoom=(Controls?.FindAction("ZoomOut")?.IsPressed()==true?1:0)-
                    (Controls?.FindAction("ZoomIn")?.IsPressed()==true?1:0);
                Distance=Mathf.Clamp(Distance+zoom*Distance*dt,8,240);
            }
            if(mouse!=null&&!overUi&&!InputBlocked&&!dragPending&&Application.isFocused)
            {
                Distance=Mathf.Clamp(Distance-(Controls?.FindAction("Zoom")?.ReadValue<float>()??0)*0.025f,8,240);
                if(Controls?.FindAction("Orbit")?.IsPressed()==true)
                    Yaw+=(Controls.FindAction("PointerDelta")?.ReadValue<Vector2>().x??0)*0.2f;
            }
            Target=ClampTarget(Target);
            if(ReducedMotion){viewTarget=Target;viewYaw=Yaw;viewDistance=Distance;velocity=Vector3.zero;yawVelocity=distanceVelocity=0;}
            else
            {
                viewTarget=Vector3.SmoothDamp(viewTarget,Target,ref velocity,0.15f,Mathf.Infinity,dt);
                viewYaw=Mathf.SmoothDampAngle(viewYaw,Yaw,ref yawVelocity,0.15f,Mathf.Infinity,dt);
                viewDistance=Mathf.SmoothDamp(viewDistance,Distance,ref distanceVelocity,0.15f,Mathf.Infinity,dt);
            }
            Place(viewTarget,viewYaw,viewDistance);
        }
        private Vector3 ClampTarget(Vector3 target)
        {
            target.x=Mathf.Clamp(target.x,0,MapLimit);
            target.z=Mathf.Clamp(target.z,0,MapLimit);
            if(GroundSampler!=null)target.y=Mathf.Max(2,GroundSampler(target)+.6f);
            return target;
        }
        internal void AbortDrag(){dragPending=dragging=false;}

        internal DragResult UpdateDrag(Vector2 point,bool pressed,bool held,bool released,bool overUi,float threshold=5)
        {
            if(pressed&&!overUi)
            {
                dragPending=true;
                dragging=false;
                dragStart=lastDragPoint=point;
                dragPlane=new Plane(Vector3.up,new Vector3(0,viewTarget.y,0));
            }
            if(!dragPending)return DragResult.None;
            if(!held&&!released){AbortDrag();return DragResult.None;}
            if(!dragging&&(point-dragStart).sqrMagnitude>=threshold*threshold)
            {
                dragging=true;
                Target=viewTarget;
                Yaw=viewYaw;
                Distance=viewDistance;
                velocity=Vector3.zero;
                yawVelocity=distanceVelocity=0;
            }
            if(dragging&&point!=lastDragPoint)
            {
                // Project both cursor positions through the rendered camera so the distance
                // per pixel follows its zoom, pitch and yaw.
                var from=viewCamera.ScreenPointToRay(lastDragPoint);
                var to=viewCamera.ScreenPointToRay(point);
                if(dragPlane.Raycast(from,out float start)&&dragPlane.Raycast(to,out float end))
                {
                    var offset=from.GetPoint(start)-to.GetPoint(end);
                    offset.y=0;
                    viewTarget=Target=ClampTarget(Target+offset);
                    Place(viewTarget,viewYaw,viewDistance);
                }
                lastDragPoint=point;
            }
            if(!released)return DragResult.Grab;
            bool tap=!dragging&&!overUi;
            AbortDrag();
            return tap?DragResult.Tap:DragResult.Grab;
        }

        internal void Pinch(float zoomRatio, float rotation)
        {
            Distance = Mathf.Clamp(Distance * zoomRatio, 8, 240);
            Yaw += rotation;
        }
        private void Place(Vector3 focus,float yaw,float distance)
        {
            if(GroundSampler!=null)focus.y=Mathf.Max(focus.y,GroundSampler(focus)+.6f);
            Quaternion rotation=Quaternion.Euler(Pitch,yaw,0);Vector3 eye=focus-rotation*Vector3.forward*distance;
            if(GroundSampler!=null)
            {
                // Eye plus a conservative near-plane footprint; no physics/simulation writes.
                for(int pass=0;pass<3;pass++)
                {
                    float height=GroundSampler(eye)+1.5f;
                    foreach(var offset in GroundProbes)height=Mathf.Max(height,GroundSampler(eye+offset*.8f)+1.5f);
                    eye.y=Mathf.Max(eye.y,height);
                }
                rotation=Quaternion.LookRotation(focus-eye,Vector3.up);
            }
            transform.SetPositionAndRotation(eye,rotation);
        }
        public void Snap() {AbortDrag();viewTarget=Target;viewYaw=Yaw;viewDistance=Distance;velocity=Vector3.zero;yawVelocity=distanceVelocity=0;Place(Target,Yaw,Distance);}
        internal void SnapTo(Vector3 position)
        {
            Target=ClampTarget(position);
            Snap();
            snapFrame=Time.frameCount;
        }
    }
}
