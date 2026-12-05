using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private readonly Dictionary<InputBindings.Slot,Button> bindingButtons=new Dictionary<InputBindings.Slot,Button>();
        private InputBindings.Slot bindingCapture;
        private TMP_Text bindingFeedback;
        private int bindingConsumedFrame=-1;
        private EventSystem captureEvents;
        private bool previousNavigation;
        private bool mobileKeyboard;
        private double nextKeyboardCheck;

        private bool KeyboardSettingsAvailable => !Application.isMobilePlatform || mobileKeyboard;

        private void UpdateKeyboardAvailability(bool enteringPage=false)
        {
            if(!Application.isMobilePlatform || page is not ("settings" or "controlsHelp"))return;
            double now=Time.unscaledTimeAsDouble;
            if(!enteringPage && now<nextKeyboardCheck)return;
            nextKeyboardCheck=now+.5;
            bool connected=HasPhysicalKeyboard();
            if(connected==mobileKeyboard)return;
            mobileKeyboard=connected;
            if(enteringPage)return;
            if(!connected)CancelBindingCapture();
            ReloadPage();
        }

        private static bool HasPhysicalKeyboard()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var input=new AndroidJavaClass("android.view.InputDevice");
            using var version=new AndroidJavaClass("android.os.Build$VERSION");
            bool canCheckEnabled=version.GetStatic<int>("SDK_INT")>=27;
            int alphabetic=input.GetStatic<int>("KEYBOARD_TYPE_ALPHABETIC");
            foreach(int id in input.CallStatic<int[]>("getDeviceIds"))
            {
                using var device=input.CallStatic<AndroidJavaObject>("getDevice",id);
                if(device!=null && !device.Call<bool>("isVirtual") && (!canCheckEnabled||device.Call<bool>("isEnabled")) &&
                    device.Call<int>("getKeyboardType")==alphabetic)return true;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            return VLHasPhysicalKeyboard()!=0;
#endif
            return false;
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        private static extern int VLHasPhysicalKeyboard();
#endif

        internal bool BindingInputBlocked=>bindingCapture!=null||Time.frameCount<=bindingConsumedFrame;

        private void ControlSettings(Transform content)
        {
            bindingButtons.Clear();
            if(host.Bindings==null)return;
            ui.Label(content,L.Text("binding.summary"),14,UiTheme.Muted);
            ui.Button(content,L.Text("binding.reset"),ResetControls,true,false,UiIcon.Undo);
            string group=null;
            foreach(var slot in host.Bindings.Slots)
            {
                if(group!=slot.Group)
                {
                    group=slot.Group;
                    ui.Label(content,L.Text(group),17,UiTheme.Accent);
                }
                var entry=ui.Column(content,4,0);
                var row=ui.Row(entry);
                var name=ui.Label(row,L.Text(slot.Label),14);
                name.GetComponent<LayoutElement>().flexibleWidth=1;
                var message=ui.Label(entry,"",14,UiTheme.Accent);
                message.gameObject.SetActive(false);
                var button=ui.Button(row,host.Bindings.Display(slot,L),()=>ToggleCapture(slot,message),true,false,UiIcon.Settings);
                button.gameObject.name=slot.Label;
                var width=button.GetComponent<LayoutElement>();
                width.minWidth=width.preferredWidth=104;
                width.flexibleWidth=0;
                bindingButtons.Add(slot,button);
            }
        }

        private void ToggleCapture(InputBindings.Slot slot,TMP_Text message)
        {
            if(!KeyboardSettingsAvailable)return;
            bool wasCapturing=bindingCapture==slot;
            CancelBindingCapture();
            if(wasCapturing)return;
            bindingCapture=slot;
            bindingFeedback=message;
            bindingConsumedFrame=Time.frameCount;
            if(captureEvents==null&&EventSystem.current!=null)
            {
                captureEvents=EventSystem.current;
                previousNavigation=captureEvents.sendNavigationEvents;
                captureEvents.sendNavigationEvents=false;
            }
            ShowCaptureMessage(L.Text(slot.Optional?"binding.captureOptional":"binding.capture"));
            RefreshBindingLabels();
        }

        private void ShowCaptureMessage(string message)
        {
            bindingFeedback.text=message;
            bindingFeedback.gameObject.SetActive(true);
        }

        internal void CancelBindingCapture()
        {
            if(bindingCapture==null)return;
            bindingCapture=null;
            bindingConsumedFrame=Time.frameCount;
            if(bindingFeedback!=null)bindingFeedback.gameObject.SetActive(false);
            bindingFeedback=null;
            RefreshBindingLabels();
        }

        private void ResetControls()
        {
            CancelBindingCapture();
            if(host.SaveBinding()){RefreshBindingLabels();host.Audio.Feedback(SfxId.ui_confirm,4);}
            else {Toast(L.Text("reason.SaveWriteFailed"));host.Audio.Feedback(SfxId.ui_denied,5);}
        }

        private void RefreshBindingLabels()
        {
            foreach(var pair in bindingButtons)
            {
                if(pair.Value==null)continue;
                string current=host.Bindings.Display(pair.Key,L);
                pair.Value.GetComponentInChildren<TMP_Text>().text=pair.Key==bindingCapture?L.Text("binding.waiting"):current;
                pair.Value.GetComponent<UiTip>().Text=L.Text(pair.Key.Label)+" · "+current;
            }
            if(speedButtons.TryGetValue(0,out var pause))
                pause.GetComponent<UiTip>().Text=L.Text("ui.pauseTip",host.BindingLabel("Pause"));
        }

        internal void ReadBindingInput()
        {
            if(bindingCapture==null)
            {
                if(captureEvents!=null&&Time.frameCount>bindingConsumedFrame)
                {
                    captureEvents.sendNavigationEvents=previousNavigation;
                    captureEvents=null;
                }
                return;
            }
            if(Time.frameCount<=bindingConsumedFrame)return;
            var keyboard=Keyboard.current;
            if(keyboard?.escapeKey.wasPressedThisFrame==true){CancelBindingCapture();host.Audio.Feedback(SfxId.ui_close);return;}
            if(bindingCapture.Optional&&keyboard?.deleteKey.wasPressedThisFrame==true){ApplyCapture("");return;}
            if(keyboard!=null)foreach(var key in keyboard.allKeys)
            {
                if(!key.wasPressedThisFrame)continue;
                ApplyCapture("<Keyboard>/"+key.name);
                return;
            }
            var mouse=Mouse.current;
            if(mouse==null)return;
            if(mouse.rightButton.wasPressedThisFrame)ApplyCapture("<Mouse>/rightButton");
            else if(mouse.middleButton.wasPressedThisFrame)ApplyCapture("<Mouse>/middleButton");
            else if(mouse.backButton.wasPressedThisFrame)ApplyCapture("<Mouse>/backButton");
            else if(mouse.forwardButton.wasPressedThisFrame)ApplyCapture("<Mouse>/forwardButton");
            else if(mouse.leftButton.wasPressedThisFrame&&!IsPointerOver(mouse.position.ReadValue()))ApplyCapture("<Mouse>/leftButton");
        }

        private void ApplyCapture(string path)
        {
            if(!InputBindings.Accepts(bindingCapture,path)){ShowCaptureMessage(L.Text("binding.reserved"));host.Audio.Feedback(SfxId.ui_denied,5);return;}
            var conflict=host.Bindings.Conflict(bindingCapture,path);
            if(conflict!=null){ShowCaptureMessage(L.Text("binding.conflict",L.Text(conflict.Label)));host.Audio.Feedback(SfxId.ui_denied,5);return;}
            if(!host.SaveBinding(bindingCapture,path)){ShowCaptureMessage(L.Text("reason.SaveWriteFailed"));host.Audio.Feedback(SfxId.ui_denied,5);return;}
            CancelBindingCapture();
            host.Audio.Feedback(SfxId.ui_confirm);
        }

        private void ControlHelp()
        {
            UpdateKeyboardAvailability(true);
            var panel=Panel(L.Text("ui.help"));
            if(host.State!=null)ui.Button(panel,L.Text("tutorial.title"),()=>Show("tutorial"),icon:UiIcon.Help);
            foreach(string topic in new[]{"contract","currency","blocked","recruitment","route"})
            {
                var card=ui.Card(panel);
                ui.Heading(card,L.Text("guide."+topic),18,UiTheme.Accent);
                ui.Label(card,L.Text("guide."+topic+".body"),15);
            }
            if(KeyboardSettingsAvailable)
            {
                ui.Button(panel,L.Text("binding.title"),()=>ShowSettingsTab(ControlsTab),true,false,UiIcon.Settings);
                ui.Label(panel,L.Text("controls.full",host.BindingLabel("Drag"),host.BindingLabel("Orbit"),
                    host.BindingLabel("Interact"),host.BindingLabel("Cancel"),host.BindingLabel("FocusEntrance")),16);
            }
            else ui.Label(panel,L.Text("controls.touch"),16);
        }
    }
}
