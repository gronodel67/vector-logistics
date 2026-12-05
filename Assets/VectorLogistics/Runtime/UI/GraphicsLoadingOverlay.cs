using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private RectTransform modalBlocker,loadingOverlay;
        private TMP_Text loadingTitle,loadingPhase,loadingPercent;
        private Image loadingProgress;
        private int shownOverlayPercent=-1;
        private UltraLoadStage shownOverlayStage=(UltraLoadStage)(-1);
        private bool wasModalLocked;
        private bool unlockGuardActive;
        private bool previousInputModuleMove=true,previousInputModuleSubmit=true,previousInputModuleCancel=true,previousInputModuleClick=true;
        private bool uiInputMuted;

        internal bool UnlockGuardActive=>unlockGuardActive;

        private void BuildLoadingOverlay()
        {
            if(canvas==null)return;
            modalBlocker=ui.Box(layoutRoot,"Modal blocker",new Color(.03f,.05f,.07f,.55f));
            modalBlocker.GetComponent<Image>().sprite=null;
            UiFactory.Stretch(modalBlocker);
            modalBlocker.gameObject.SetActive(false);

            loadingOverlay=ui.Box(layoutRoot,"Ultra loading overlay",new Color(.04f,.07f,.10f,.94f));
            loadingOverlay.GetComponent<Image>().sprite=null;
            UiFactory.Stretch(loadingOverlay);

            var card=ui.Card(loadingOverlay,20);
            card.anchorMin=card.anchorMax=card.pivot=new Vector2(.5f,.5f);
            card.sizeDelta=new Vector2(440,0);
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;

            var header=ui.Row(card);
            header.GetComponent<LayoutElement>().minHeight=34;
            ui.Icon(header,UiIcon.Settings,26,UiTheme.Accent);
            loadingTitle=ui.Heading(header,L.Text("settings.graphicsLoading"),21);
            loadingTitle.GetComponent<LayoutElement>().flexibleWidth=1;

            var statusRow=ui.Row(card);
            statusRow.GetComponent<LayoutElement>().minHeight=26;
            loadingPhase=ui.Label(statusRow,"",15,UiTheme.Muted);
            loadingPhase.GetComponent<LayoutElement>().flexibleWidth=1;
            loadingPhase.enableWordWrapping=false;
            loadingPhase.overflowMode=TextOverflowModes.Ellipsis;
            loadingPercent=ui.Heading(statusRow,"",16,UiTheme.Accent);
            loadingPercent.enableWordWrapping=false;
            loadingPercent.alignment=TextAlignmentOptions.Right;
            loadingPercent.GetComponent<LayoutElement>().minWidth=56;

            loadingProgress=ui.Progress(card,0,UiTheme.Accent);
            loadingOverlay.gameObject.SetActive(false);
            shownOverlayPercent=-1;
            shownOverlayStage=(UltraLoadStage)(-1);
        }

        internal void RebuildLoadingOverlay()
        {
            if(modalBlocker!=null)Object.Destroy(modalBlocker.gameObject);
            if(loadingOverlay!=null)Object.Destroy(loadingOverlay.gameObject);
            BuildLoadingOverlay();
            SyncLoadingUi();
        }

        internal void BeginUnlockInputGuard()
        {
            if(IsAnyInputPressed())unlockGuardActive=true;
            ApplyUiInputMute(host.ModalInputLocked||unlockGuardActive,host.GraphicsCanCancel);
        }

        internal void SyncLoadingUi()
        {
            bool locked=host.ModalInputLocked;
            if(wasModalLocked&&!locked)
            {
                if(IsAnyInputPressed())unlockGuardActive=true;
            }
            if(unlockGuardActive&&!IsAnyInputPressed())
            {
                unlockGuardActive=false;
                var sys=EventSystem.current;
            var module=sys!=null?sys.GetComponent<InputSystemUIInputModule>():null;
                if(module!=null&&module.enabled)
                {
                    module.enabled=false;
                    module.enabled=true;
                }
                if(!locked)RestoreValidFocus();
            }
            wasModalLocked=locked;

            bool showAutoOverlay=host.ModalOverlayLoading&&UltraTransitionHost.Active==null;
            if(loadingOverlay!=null)
            {
                if(loadingOverlay.gameObject.activeSelf!=showAutoOverlay)
                    loadingOverlay.gameObject.SetActive(showAutoOverlay);
                if(showAutoOverlay)
                {
                    if(loadingTitle!=null)loadingTitle.text=L.Text("settings.graphicsLoading");
                    var stage=host.LoadingStage;
                    int percent=host.LoadingPercent;
                    if(shownOverlayStage!=stage)
                    {
                        shownOverlayStage=stage;
                        if(loadingPhase!=null)loadingPhase.text=L.Text(UltraTransitionHost.PhaseKey(stage));
                    }
                    if(shownOverlayPercent!=percent)
                    {
                        shownOverlayPercent=percent;
                        if(loadingPercent!=null)loadingPercent.text=L.Text("settings.graphicsPercent",percent);
                        if(loadingProgress!=null)loadingProgress.rectTransform.anchorMax=new Vector2(percent/100f,1);
                    }
                }
                else
                {
                    shownOverlayPercent=-1;
                    shownOverlayStage=(UltraLoadStage)(-1);
                }
            }

            bool showBlocker=locked&&!showAutoOverlay&&UltraTransitionHost.Active==null;
            if(modalBlocker!=null&&modalBlocker.gameObject.activeSelf!=showBlocker)
                modalBlocker.gameObject.SetActive(showBlocker);

            SetDrawerInteractable(!host.ModalOverlayLoading&&!(host.GraphicsLoading&&host.GraphicsCancelling));
            SyncMenuHeaderInput();
            if(host.ModalOverlayLoading||unlockGuardActive||host.GraphicsCancelling)
            {
                if(EventSystem.current!=null&&EventSystem.current.currentSelectedGameObject!=null)
                    EventSystem.current.SetSelectedGameObject(null);
            }
            ApplyUiInputMute(locked||unlockGuardActive,host.GraphicsCanCancel&&!unlockGuardActive);
            SyncModalLayerOrder();
        }

        private void SyncModalLayerOrder()
        {
            int index=layoutRoot.childCount-1;
            Place(loadingOverlay);Place(toastBox);Place(drawer);Place(modalBlocker);
            void Place(RectTransform layer)
            {
                if(layer==null||!layer.gameObject.activeSelf)return;
                int current=layer.GetSiblingIndex();
                if(current<index)layer.SetSiblingIndex(index);
                index--;
            }
        }

        private void SetDrawerInteractable(bool interactable)
        {
            if(drawer==null)return;
            var group=drawer.GetComponent<CanvasGroup>();
            if(group==null)
            {
                if(interactable)return;
                group=drawer.gameObject.AddComponent<CanvasGroup>();
            }
            group.interactable=interactable;
            group.blocksRaycasts=interactable;
        }

        internal void RestoreValidFocus()
        {
            if(EventSystem.current==null||host.ModalInputLocked||unlockGuardActive)return;
            if(MenuOwnsInput&&restoreMenuLocation!=null){RestoreMenuView();return;}
            var current=EventSystem.current.currentSelectedGameObject;
            if(current!=null)
            {
                var currentSel=current.GetComponent<Selectable>();
                if(currentSel!=null&&currentSel.IsActive()&&currentSel.IsInteractable())return;
            }
            if(MenuOwnsInput&&Available(preferredMenuFocus)){preferredMenuFocus.Select();return;}
            var scope=drawer!=null?(RectTransform)drawer:hud!=null&&hud.gameObject.activeInHierarchy?hud:layoutRoot;
            if(scope==null)return;
            foreach(var sel in scope.GetComponentsInChildren<Selectable>())
            {
                if(sel.IsActive()&&sel.IsInteractable())
                {
                    sel.Select();
                    return;
                }
            }
        }

        private void ApplyUiInputMute(bool muted,bool allowCancel)
        {
            var sys=EventSystem.current;
            var module=sys!=null?sys.GetComponent<InputSystemUIInputModule>():null;
            if(module==null)return;
            if(!muted)
            {
                if(!uiInputMuted)return;
                uiInputMuted=false;
                if(module.move!=null&&previousInputModuleMove)module.move.action.Enable();
                if(module.submit!=null&&previousInputModuleSubmit)module.submit.action.Enable();
                if(module.cancel!=null&&previousInputModuleCancel)module.cancel.action.Enable();
                if(module.leftClick!=null&&previousInputModuleClick)module.leftClick.action.Enable();
                return;
            }
            if(!uiInputMuted)
            {
                uiInputMuted=true;
                previousInputModuleMove=module.move?.action?.enabled??false;
                previousInputModuleSubmit=module.submit?.action?.enabled??false;
                previousInputModuleCancel=module.cancel?.action?.enabled??false;
                previousInputModuleClick=module.leftClick?.action?.enabled??false;
            }
            if(allowCancel)
            {
                if(module.move!=null&&previousInputModuleMove)module.move.action.Enable();
                if(module.submit!=null&&previousInputModuleSubmit)module.submit.action.Enable();
                if(module.cancel!=null&&previousInputModuleCancel)module.cancel.action.Enable();
                if(module.leftClick!=null&&previousInputModuleClick)module.leftClick.action.Enable();
            }
            else
            {
                module.move?.action?.Disable();
                module.submit?.action?.Disable();
                module.cancel?.action?.Disable();
                module.leftClick?.action?.Disable();
            }
        }

        private static bool IsAnyInputPressed()
        {
            var mouse=Mouse.current;
            if(mouse!=null&&(mouse.leftButton.isPressed||mouse.rightButton.isPressed||mouse.middleButton.isPressed))
                return true;
            var kb=Keyboard.current;
            if(kb!=null&&(kb.enterKey.isPressed||kb.numpadEnterKey.isPressed||kb.spaceKey.isPressed||
                kb.escapeKey.isPressed||kb.tabKey.isPressed||kb.upArrowKey.isPressed||
                kb.downArrowKey.isPressed||kb.leftArrowKey.isPressed||kb.rightArrowKey.isPressed))
                return true;
            var pad=Gamepad.current;
            if(pad!=null&&(pad.buttonSouth.isPressed||pad.buttonEast.isPressed||pad.buttonWest.isPressed||
                pad.buttonNorth.isPressed||pad.startButton.isPressed||pad.selectButton.isPressed||
                pad.dpad.up.isPressed||pad.dpad.down.isPressed||pad.dpad.left.isPressed||pad.dpad.right.isPressed||
                pad.leftStick.ReadValue().sqrMagnitude>.25f))
                return true;
            return false;
        }
    }
}
