using System;
using System.Collections.Generic;
using UnityEngine;
namespace VectorLogistics.Runtime
{
    public enum UiIcon {Build,Route,Market,Hire,Contract,Ledger,Save,Settings,Menu,Ore,Coal,Steel,Boards,Warehouse,Bunkhouse,Mine,Steelworks,Camp,Gate,Truck,Machine,Worker,Road,Working,NoMaterials,NoWorkers,Construction,Breakdown,Cash,Profit,Deadline,Play,Pause,Fast2,Fast4,Close,Up,Down,Delete,Center,Load,Unload,Add,Check,Info,Error,Volume,Language,Window,Help,Clock,Empty,Undo,Logo,Sun,Moon,Auto}
    // Original geometric paths; no external icon/font dependency and no rasterized words.
    public static class IconLibrary
    {
        private static Sprite[] sprites;
        public static Texture2D Atlas {get;private set;}
        public static void Configure(Sprite[] icons){if(icons!=null&&icons.Length>=(int)UiIcon.Auto)sprites=icons;}
        public static Sprite Get(UiIcon icon){if(sprites==null)Generate();return sprites[Mathf.Clamp((int)icon,0,(int)UiIcon.Auto-1)];}
        public static readonly string[] Paths={
            "9,39 9,20 20,11 20,24 30,17 30,24 39,24 39,39 9,39;15,31 15,35;24,31 24,35;33,31 33,35",
            "12,11 35,11 35,25 13,25 13,38 37,38;12,7 12,15;8,11 16,11;33,34 37,38 33,42",
            "6,10 11,10 16,31 35,31 40,16 13,16;19,36 19,39;32,36 32,39",
            "15,31 15,37 32,37 32,31;34,18 42,18;38,14 38,22",
            "13,9 34,9 34,40 13,40 13,9;18,16 29,16;18,23 29,23;18,30 27,30",
            "9,8 9,39 40,39;17,32 17,25;26,32 26,18;35,32 35,11",
            "10,8 35,8 40,13 40,40 9,40 9,8;17,8 17,21 32,21 32,8;17,40 17,29 33,29 33,40",
            "19,8 29,8 31,15 39,17 39,30 31,32 29,40 19,40 17,32 9,30 9,17 17,15 19,8",
            "10,13 38,13;10,24 38,24;10,35 38,35",
            "8,31 13,16 26,9 36,17 40,32 29,39 13,38 8,31;13,16 25,25 36,17;25,25 29,39;13,16 13,38",
            "8,32 10,22 19,19 24,9 35,16 39,33 29,39 16,39 8,32;19,19 28,27 39,33;28,27 24,9",
            "6,28 31,28 40,17 17,17 6,28 9,35 34,35 40,28;17,17 20,23 40,23",
            "8,16 37,12 40,20 11,24 8,16;9,29 38,25 40,33 11,37 9,29;17,16 18,21;19,29 20,34",
            "8,38 8,19 24,9 40,19 40,38 8,38;16,38 16,23 32,23 32,38;20,28 28,28;20,33 28,33",
            "10,9 38,9 38,40 10,40 10,9;17,17 20,17;28,17 31,17;17,25 20,25;28,25 31,25;21,40 21,32 28,32 28,40",
            "8,34 36,16 39,21 11,39 8,34;12,32 12,41;32,24 32,41;8,11 20,11 18,23 10,23 8,11",
            "9,39 9,24 20,18 20,27 30,21 30,39 9,39;32,39 32,9 38,9 38,39;15,32 15,35;24,31 24,35",
            "8,18 40,18 40,37 8,37 8,18;15,24 23,24 23,31 15,31 15,24;31,37 31,25 36,25",
            "9,39 9,10 20,10 20,39;24,20 40,20;34,14 40,20 34,26",
            "7,29 7,15 27,15 27,33 7,33;27,22 35,22 41,29 41,33 27,33;31,22 31,29 41,29",
            "9,35 29,35 29,41 9,41 9,35;13,31 13,20 25,20 25,31 13,31;24,20 31,10 38,15 37,29 43,32 37,35 34,31 35,17 31,15 28,23",
            "13,30 13,39 35,39 35,30;13,18 35,18;16,18 17,11 24,8 31,11 32,18;24,9 24,17",
            "10,40 17,8;31,8 38,40;24,10 24,16;24,23 24,29;24,36 24,40",
            "10,26 18,34 37,14;9,12 16,7 22,12;38,35 31,41 25,36",
            "9,16 24,9 39,16 39,34 24,41 9,34 9,16;9,16 24,24 39,16;24,24 24,41;8,7 41,41",
            "13,30 13,39 35,39 35,30;13,18 35,18;16,18 17,11 24,8 31,11 32,18;8,7 41,41",
            "9,40 9,12 39,12 39,40;9,26 39,26;24,12 24,40;9,12 24,26 39,12",
            "9,10 20,10 22,17 29,17 31,10 40,10 36,21 30,25 29,39 20,39 19,25 13,21 9,10;36,30 42,42;42,30 36,42",
            "10,12 38,12 38,36 10,36 10,12;10,19 38,19;14,28 17,28;24,28 33,28",
            "8,35 19,24 27,29 39,12;29,12 39,12 39,22",
            "10,13 38,13 38,40 10,40 10,13;16,8 16,18;32,8 32,18;10,23 38,23;18,29 24,29;18,34 30,34",
            "17,9 38,24 17,39 17,9",
            "17,10 17,38;31,10 31,38",
            "10,10 24,24 10,38;25,10 39,24 25,38",
            "7,11 18,24 7,37;19,11 30,24 19,37;31,11 42,24 31,37",
            "12,12 36,36;36,12 12,36",
            "12,28 24,16 36,28",
            "12,20 24,32 36,20",
            "12,15 36,15;18,15 18,9 30,9 30,15;15,15 17,40 32,40 34,15;22,21 22,34;28,21 28,34",
            "24,6 24,15;24,33 24,42;6,24 15,24;33,24 42,24",
            "24,8 24,32;15,23 24,32 33,23;10,32 10,40 38,40 38,32",
            "24,33 24,9;15,18 24,9 33,18;10,32 10,40 38,40 38,32",
            "10,24 38,24;24,10 24,38",
            "10,24 20,34 38,13",
            "24,11 24,13;24,21 24,36",
            "24,8 42,40 6,40 24,8;24,19 24,28;24,33 24,34",
            "8,19 17,19 28,10 28,38 17,29 8,29 8,19;34,16 40,24 34,32",
            "7,13 41,13;24,7 24,13;13,13 19,26 34,37;35,13 29,26 14,37;26,39 35,21 44,39;30,32 40,32",
            "8,11 40,11 40,33 8,33 8,11;24,33 24,40;16,40 32,40",
            "16,15 20,10 29,10 34,15 34,21 24,27 24,31;24,37 24,38",
            "24,13 24,25 33,30",
            "8,16 24,8 40,16 40,35 24,42 8,35 8,16;8,16 24,25 40,16;24,25 24,42",
            "17,10 8,19 17,28;8,19 29,19 39,29 39,38",
            "6,10 16,14 24,32 32,14 42,10 24,41 6,10",
            "24,4 24,10;24,38 24,44;4,24 10,24;38,24 44,24;10,10 14,14;34,34 38,38;10,38 14,34;34,14 38,10",
            "29,6 20,11 16,20 17,29 24,36 33,38 41,34 35,42 24,44 13,38 7,28 8,17 16,8 29,6"
        };
        public static void Generate()
        {
            const int tile=64,size=512;Atlas=new Texture2D(size,size,TextureFormat.RGBA32,false);var pixels=new Color32[size*size];sprites=new Sprite[(int)UiIcon.Auto];
            for(int i=0;i<sprites.Length;i++)
            {
                var lines=new List<Vector2[]>();foreach(string path in Paths[i].Split(';')){var points=new List<Vector2>();foreach(string pair in path.Split(' ')){var n=pair.Split(',');points.Add(new Vector2(float.Parse(n[0],System.Globalization.CultureInfo.InvariantCulture),float.Parse(n[1],System.Globalization.CultureInfo.InvariantCulture)));}lines.Add(points.ToArray());}
                if(i==(int)UiIcon.Settings||i==(int)UiIcon.Deadline||i==(int)UiIcon.Info||i==(int)UiIcon.Help||i==(int)UiIcon.Clock||i==(int)UiIcon.Center)
                {float radius=i==(int)UiIcon.Settings?6:i==(int)UiIcon.Center?9:19;var circle=new Vector2[33];for(int c=0;c<33;c++)circle[c]=new Vector2(24+Mathf.Cos(c*Mathf.PI/16)*radius,24+Mathf.Sin(c*Mathf.PI/16)*radius);lines.Add(circle);}
                if(i==(int)UiIcon.Sun){var circle=new Vector2[25];for(int c=0;c<25;c++)circle[c]=new Vector2(24+Mathf.Cos(c*Mathf.PI/12)*9,24+Mathf.Sin(c*Mathf.PI/12)*9);lines.Add(circle);}
                for(int y=0;y<tile;y++)for(int x=0;x<tile;x++)
                {
                    var p=new Vector2((x+.5f)*48/tile,(y+.5f)*48/tile);float distance=100;
                    foreach(var line in lines)for(int k=1;k<line.Length;k++){var a=line[k-1];var v=line[k]-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,v)/Mathf.Max(.001f,v.sqrMagnitude));distance=Mathf.Min(distance,(p-a-v*t).magnitude);}
                    Color pixel=new Color(1,1,1,Mathf.Clamp01((1.65f-distance)*tile/48));
                    if(i==(int)UiIcon.Logo){bool Inside(Vector2 a,Vector2 b,Vector2 c){float Cross(Vector2 u,Vector2 v)=>u.x*v.y-u.y*v.x;float d1=Cross(b-a,p-a),d2=Cross(c-b,p-b),d3=Cross(a-c,p-c);return d1>=0&&d2>=0&&d3>=0||d1<=0&&d2<=0&&d3<=0;}pixel=Color.clear;if(Inside(new Vector2(5,9),new Vector2(17,14),new Vector2(25,41)))pixel=UiTheme.Coral;if(Inside(new Vector2(25,41),new Vector2(30,15),new Vector2(44,8)))pixel=UiTheme.Accent;}
                    pixels[((i/8)*tile+(tile-1-y))*size+(i%8)*tile+x]=pixel;
                }
            }
            Atlas.SetPixels32(pixels);Atlas.Apply();Atlas.filterMode=FilterMode.Bilinear;Atlas.wrapMode=TextureWrapMode.Clamp;
            for(int i=0;i<sprites.Length;i++){sprites[i]=Sprite.Create(Atlas,new Rect(i%8*tile,i/8*tile,tile,tile),new Vector2(.5f,.5f),64);sprites[i].name=((UiIcon)i).ToString();}
        }
        public static UiIcon ForKey(string key)
        {
            string k=key.ToLowerInvariant();if(k.Contains("residence"))return UiIcon.Bunkhouse;if(k.Contains("canteen")||k.Contains("food"))return UiIcon.Market;if(k.Contains("shop")||k.Contains("householdgoods"))return UiIcon.Warehouse;if(k.Contains("clinic"))return UiIcon.Worker;if(k.Contains("credits")||k.Contains("about")||k.Contains("info"))return UiIcon.Info;
            if(k.Contains("insufficientcash"))return UiIcon.Cash;if(k.Contains("invalid")||k.Contains("failed"))return UiIcon.Error;
            if(k.Contains("insufficientmaterials")||k.Contains("destinationfull"))return UiIcon.NoMaterials;if(k.Contains("noarrivedworkers")||k.Contains("noworkers"))return UiIcon.NoWorkers;
            if(k.Contains("loggingcamp")||k.Contains("sawmill"))return UiIcon.Build;
            if(k.Contains("timber")||k.Contains("furniture"))return UiIcon.Boards;
            if(k.Contains("crudeoil")||k.Contains("oilfield"))return UiIcon.Mine;
            if(k.Contains("petroleumproducts")||k.Contains("refinery"))return UiIcon.Unload;
            if(k.Contains("machineparts")||k.Contains("partsplant"))return UiIcon.Machine;
            if(k.Contains("industrialchemicals")||k.Contains("chemicalplant"))return UiIcon.Steelworks;
            if(k.Contains("ownsteel"))return UiIcon.Steel;
            if(k.Contains("ironore"))return UiIcon.Ore;if(k.Contains("coal"))return UiIcon.Coal;if(k.Contains("boards"))return UiIcon.Boards;
            if(k.Contains("warehouse"))return UiIcon.Warehouse;if(k.Contains("bunkhouse")||k.Contains("housing"))return UiIcon.Bunkhouse;if(k.Contains("steelworks"))return UiIcon.Steelworks;if(k.Contains("mine"))return UiIcon.Mine;if(k.Contains("steel"))return UiIcon.Steel;
            if(k.Contains("camp"))return UiIcon.Camp;if(k.Contains("gate"))return UiIcon.Gate;if(k.Contains("truck"))return UiIcon.Truck;if(k.Contains("machine"))return UiIcon.Machine;if(k.Contains("worker"))return UiIcon.Worker;if(k.Contains("road"))return UiIcon.Road;
            if(k.Contains("close")||k.Contains("cancel")||k.Contains("exit"))return UiIcon.Close;if(k.Contains("delete")||k.Contains("remove"))return UiIcon.Delete;
            if(k.Contains("add"))return UiIcon.Add;if(k.Contains("unload"))return UiIcon.Unload;if(k.Contains("load")||k.Contains("backup"))return UiIcon.Load;
            if(k.Contains("center")||k.Contains("mappreview"))return UiIcon.Center;if(k.Contains("action.up"))return UiIcon.Up;if(k.Contains("action.down"))return UiIcon.Down;
            if(k.Contains("apply")||k.Contains("validate"))return UiIcon.Check;if(k.Contains("disable")||k.Contains("pause"))return UiIcon.Pause;if(k.Contains("enable")||k.Contains("start")||k.Contains("continue"))return UiIcon.Play;
            if(k.Contains("new"))return UiIcon.Add;if(k.Contains("build"))return UiIcon.Build;if(k.Contains("route"))return UiIcon.Route;if(k.Contains("market")||k.Contains("order"))return UiIcon.Market;if(k.Contains("hire")||k.Contains("recruit"))return UiIcon.Hire;
            if(k.Contains("contract")||k.Contains("won"))return UiIcon.Contract;if(k.Contains("ledger")||k.Contains("finance"))return UiIcon.Ledger;if(k.Contains("save"))return UiIcon.Save;if(k.Contains("settings"))return UiIcon.Settings;if(k.Contains("menu"))return UiIcon.Menu;
            if(k.Contains("credits")||k.Contains("about")||k.Contains("info"))return UiIcon.Info;if(k.Contains("reason"))return UiIcon.Error;return UiIcon.Check;
        }
    }
}
