using System;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    internal readonly struct UltraTransitionRecord
    {
        public readonly long OperationId;
        public readonly string Reason,Stage,Scene,RequestedPreset,AppliedPreset,Outcome,BuildId,CatalogVersion,Detail;
        public readonly int Percent;
        public readonly bool ModalLocked;
        public readonly double ElapsedMs;

        public UltraTransitionRecord(long operationId,string reason,string stage,int percent,bool modalLocked,
            string scene,string requestedPreset,string appliedPreset,string outcome,string buildId,string catalogVersion,
            double elapsedMs,string detail=null)
        {
            OperationId=operationId;
            Reason=reason;
            Stage=stage;
            Percent=percent;
            ModalLocked=modalLocked;
            Scene=scene;
            RequestedPreset=requestedPreset;
            AppliedPreset=appliedPreset;
            Outcome=outcome;
            BuildId=buildId;
            CatalogVersion=catalogVersion;
            ElapsedMs=elapsedMs;
            Detail=detail;
        }
    }

    internal sealed class UltraTransitionHost : MonoBehaviour
    {
        private static long nextOperationId=1;
        internal static UltraTransitionHost Active { get; private set; }
        internal static readonly List<UltraTransitionRecord> History=new List<UltraTransitionRecord>();

        internal long OperationId { get; private set; }
        internal UltraLoadStage Stage { get; private set; }
        internal int Percent { get; private set; }
        internal bool Claimed { get; private set; }
        internal bool IsCompleted { get; private set; }
        internal double StartedRealtime { get; private set; }

        private UltraPackage transferredPackage;
        private Canvas canvas;
        private TMP_Text titleLabel,phaseLabel,percentLabel;
        private Image progressFill;
        private LocalizationCatalog localization;
        private int shownPercent=-1;
        private UltraLoadStage shownStage=(UltraLoadStage)(-1);

        internal static long NextOperationId()=>Interlocked.Increment(ref nextOperationId);

        internal static void RecordHistory(UltraTransitionRecord entry)
        {
            History.Add(entry);
            if(History.Count>512)History.RemoveRange(0,History.Count-512);
        }

        internal static string PhaseKey(UltraLoadStage stage)=>stage switch
        {
            UltraLoadStage.Scene=>"settings.graphicsPhaseScene",
            UltraLoadStage.Files=>"settings.graphicsPhaseFiles",
            UltraLoadStage.Models=>"settings.graphicsPhaseModels",
            UltraLoadStage.Catalog=>"settings.graphicsPhaseCatalog",
            UltraLoadStage.Shaders=>"settings.graphicsPhaseShaders",
            UltraLoadStage.Applying=>"settings.graphicsPhaseApplying",
            _=>"settings.graphicsPhaseReady"
        };

        internal static UltraTransitionHost BeginReturnToMainMenu(GameHost sourceHost,UltraPackage package)
        {
            if(Active!=null)
            {
                Active.ReleaseOverlay();
            }
            var root=new GameObject("Ultra Transition Host");
            DontDestroyOnLoad(root);
            var transition=root.AddComponent<UltraTransitionHost>();
            Active=transition;
            transition.OperationId=NextOperationId();
            transition.StartedRealtime=Time.realtimeSinceStartupAsDouble;
            transition.localization=sourceHost.L;
            transition.transferredPackage=package;
            transition.Stage=UltraLoadStage.Scene;
            transition.Percent=0;
            transition.BuildCanvas(sourceHost);
            transition.UpdateProgress(UltraLoadStage.Scene,0);
            RecordHistory(new UltraTransitionRecord(
                transition.OperationId,"ReturnToMainMenu",UltraLoadStage.Scene.ToString(),0,true,
                SceneManager.GetActiveScene().name,"Ultra",sourceHost.AppliedGraphicsPreset.ToString(),
                "Started",sourceHost.Content?.BuildId,package?.Catalog?.Version,0));
            return transition;
        }

        internal static UltraTransitionHost ClaimActive()
        {
            if(Active==null||Active.Claimed)return null;
            Active.Claimed=true;
            return Active;
        }

        internal UltraPackage TakePackage()
        {
            var pkg=transferredPackage;
            transferredPackage=null;
            return pkg;
        }

        internal void UpdateLocalization(LocalizationCatalog catalog,int uiScale)
        {
            if(catalog!=null)localization=catalog;
            if(canvas!=null)
            {
                var scaler=canvas.GetComponent<CanvasScaler>();
                if(scaler!=null)scaler.referenceResolution=new Vector2(1280,720)/(uiScale/100f);
            }
            if(titleLabel!=null&&localization!=null)
                titleLabel.text=localization.Text("settings.graphicsLoading");
            RefreshWidgets(true);
        }

        internal void UpdateProgress(UltraLoadStage stage,float normalized)
        {
            Stage=stage;
            int target=stage==UltraLoadStage.Ready?100:Mathf.Clamp(Mathf.FloorToInt(normalized*100f),0,99);
            if(target>Percent)Percent=target;
            RefreshWidgets(false);
        }

        internal void Complete()
        {
            Stage=UltraLoadStage.Ready;
            Percent=100;
            IsCompleted=true;
            RefreshWidgets(true);
        }

        internal void ReleaseOverlay()
        {
            if(Active==this)Active=null;
            transferredPackage?.Release();
            transferredPackage=null;
            if(this!=null&&gameObject!=null)Destroy(gameObject);
        }

        private void BuildCanvas(GameHost host)
        {
            canvas=gameObject.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=31900;
            var scaler=gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,720)/(host.Settings.UiScale/100f);
            scaler.matchWidthOrHeight=1;
            gameObject.AddComponent<GraphicRaycaster>();

            var factory=new UiFactory(host.Content.Font){Catalog=localization};
            var scrim=factory.Box(transform,"Transition modal",new Color(.04f,.07f,.10f,.94f));
            scrim.GetComponent<Image>().sprite=null;
            UiFactory.Stretch(scrim);

            var card=factory.Card(scrim,20);
            card.anchorMin=card.anchorMax=card.pivot=new Vector2(.5f,.5f);
            card.sizeDelta=new Vector2(440,0);
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;

            var header=factory.Row(card);
            header.GetComponent<LayoutElement>().minHeight=34;
            factory.Icon(header,UiIcon.Settings,26,UiTheme.Accent);
            titleLabel=factory.Heading(header,localization.Text("settings.graphicsLoading"),21);
            titleLabel.GetComponent<LayoutElement>().flexibleWidth=1;

            var statusRow=factory.Row(card);
            statusRow.GetComponent<LayoutElement>().minHeight=26;
            phaseLabel=factory.Label(statusRow,"",15,UiTheme.Muted);
            phaseLabel.GetComponent<LayoutElement>().flexibleWidth=1;
            phaseLabel.enableWordWrapping=false;
            phaseLabel.overflowMode=TextOverflowModes.Ellipsis;
            percentLabel=factory.Heading(statusRow,"",16,UiTheme.Accent);
            percentLabel.enableWordWrapping=false;
            percentLabel.alignment=TextAlignmentOptions.Right;
            percentLabel.GetComponent<LayoutElement>().minWidth=56;

            progressFill=factory.Progress(card,0,UiTheme.Accent);
        }

        private void RefreshWidgets(bool force)
        {
            if(phaseLabel==null||percentLabel==null||progressFill==null||localization==null)return;
            if(force||shownStage!=Stage)
            {
                shownStage=Stage;
                phaseLabel.text=localization.Text(PhaseKey(Stage));
            }
            if(force||shownPercent!=Percent)
            {
                shownPercent=Percent;
                percentLabel.text=localization.Text("settings.graphicsPercent",Percent);
                progressFill.rectTransform.anchorMax=new Vector2(Percent/100f,1);
            }
        }

        private void OnDestroy()
        {
            if(Active==this)Active=null;
            transferredPackage?.Release();
            transferredPackage=null;
        }
    }
}
