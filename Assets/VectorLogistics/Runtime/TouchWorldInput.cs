using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameHost
    {
        private bool touchStartedInWorld, touchMultitouch, pinchReady;
        private Vector2 pinchSpan;
        private CellPos? touchPlacementCell;

        private void TouchWorldInput(Touchscreen screen)
        {
            var primary = screen.primaryTouch;
            bool pressed = primary.press.wasPressedThisFrame;
            bool held = primary.press.isPressed;
            bool released = primary.press.wasReleasedThisFrame;
            var point = primary.position.ReadValue();
            if (World == null || CameraController.InputBlocked || !Application.isFocused)
            {
                CameraController.AbortDrag();
                touchStartedInWorld = pinchReady = false;
                touchMultitouch = held;
                if (World != null && touchPlacementCell.HasValue) ClearPlacement();
                return;
            }

            if (pressed)
            {
                touchStartedInWorld = !Ui.IsPointerOver(point);
                pinchReady = touchMultitouch = false;
            }

            TouchControl first = null, second = null;
            foreach (var touch in screen.touches)
            {
                if (!touch.press.isPressed) continue;
                if (first == null) first = touch;
                else { second = touch; break; }
            }

            if (second != null)
            {
                CameraController.AbortDrag();
                if (!touchMultitouch) ClearPlacement();
                touchMultitouch = true;
                var a = first.position.ReadValue();
                var b = second.position.ReadValue();
                var span = b - a;
                bool overUi = Ui.IsPointerOver(a) || Ui.IsPointerOver(b);
                if (pinchReady && !overUi && span.sqrMagnitude >= 100)
                    CameraController.Pinch(pinchSpan.magnitude / span.magnitude, Vector2.SignedAngle(pinchSpan, span));
                pinchReady = touchStartedInWorld && !overUi && span.sqrMagnitude >= 100;
                pinchSpan = span;
                return;
            }

            pinchReady = false;
            if (touchMultitouch || !touchStartedInWorld || !(pressed || held || released)) return;
            if (primary.phase.ReadValue() == UnityEngine.InputSystem.TouchPhase.Canceled)
            {
                touchStartedInWorld = false;
                CameraController.AbortDrag();
                return;
            }
            bool over = Ui.IsPointerOver(point);
            var gesture = CameraController.UpdateDrag(point, pressed, held, released, over,
                Mathf.Clamp(Screen.height * .012f, 9f, 28f));
            if (held && (point - primary.startPosition.ReadValue()).sqrMagnitude > 64 && touchPlacementCell.HasValue)
                ClearPlacement();
            if (released) touchStartedInWorld = false;
            if (gesture == CameraController.DragResult.Tap) InteractAt(point, true, true);
        }

        internal void RotateTouchPlacement()
        {
            if (!BuildTool.HasValue || BuildTool == BuildingKind.Road) return;
            var cell = touchPlacementCell;
            Rotation = (Rotation + 1) % 4;
            previewHintCurrent = false;
            if (cell.HasValue) UpdatePlacement(cell, false);
            Audio.Feedback(SfxId.plan_rotate);
        }

        internal void CancelTouchPlacement()
        {
            ResetFreightTool();
            BuildTool = null;
            roadStart = null;
            ClearPlacement();
            Audio.Feedback(SfxId.ui_close);
        }
    }
}
