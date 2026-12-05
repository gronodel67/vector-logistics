using UnityEngine;
using UnityEngine.UI;
namespace VectorLogistics.Runtime
{
    public sealed class ScrollFocus : MonoBehaviour,UnityEngine.EventSystems.ISelectHandler
    {
        internal string SemanticId;
        public void OnSelect(UnityEngine.EventSystems.BaseEventData data)=>Reveal();
        internal void Reveal()
        {
            var scroll=GetComponentInParent<ScrollRect>();if(scroll==null)return;Canvas.ForceUpdateCanvases();
            var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,(RectTransform)transform);var view=scroll.viewport.rect;
            float x=scroll.horizontal?(bounds.min.x<view.xMin?view.xMin-bounds.min.x:bounds.max.x>view.xMax?view.xMax-bounds.max.x:0):0;
            float y=scroll.vertical?(bounds.min.y<view.yMin?view.yMin-bounds.min.y:bounds.max.y>view.yMax?view.yMax-bounds.max.y:0):0;
            if(x!=0||y!=0)
            {
                scroll.StopMovement();
                if(scroll is SmoothUiScroll smooth)smooth.Reveal(y);
                else scroll.content.anchoredPosition+=new Vector2(x,y);
            }
        }
    }
}
