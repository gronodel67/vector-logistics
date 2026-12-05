using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Runtime
{
    public sealed class LocalizationCatalog
    {
        private readonly Dictionary<string,string> strings;
        private readonly CultureInfo culture;
        public const string CurrencySign="V·";
        public const string SystemPreference="system";
        private static readonly HashSet<string> RussianLocales=new HashSet<string>(StringComparer.Ordinal)
        {"ab","az","ba","be","cv","et","hy","ka","kk","ky","lt","lv","mo","os","ru","sah","tg","tk","tt","uk","uz"};
        public readonly string Language;
        public bool LongStrings;
        public LocalizationCatalog(string json,string language="ru")
        {strings=SystemJson.ParseStrings(json);Language=language;culture=CultureInfo.GetCultureInfo(language=="en"?"en-US":"ru-RU");}
        public static string ResolveLanguage(string preference)=>preference==SystemPreference?DetectSystemLanguage():preference;
        internal string GraphicsName(GraphicsPreset preset)=>Text("settings."+preset.ToString().ToLowerInvariant());

        public static string LanguageForLocale(string locale)
        {
            if(string.IsNullOrWhiteSpace(locale))return "en";
            string name=locale.Trim().Split('.', '@')[0].Replace('_','-').ToLowerInvariant();
            if(name=="ro-md")return "ru";
            int separator=name.IndexOf('-');
            return RussianLocales.Contains(separator<0?name:name.Substring(0,separator))?"ru":"en";
        }

        private static string DetectSystemLanguage()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                string name=CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).Name;
                if(name.Length!=0)return LanguageForLocale(name);
            }
            catch(CultureNotFoundException){}
#endif
#if UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            foreach(string variable in new[]{"LANGUAGE","LC_ALL","LC_MESSAGES","LANG"})
            {
                var locale=Environment.GetEnvironmentVariable(variable);
                if(!string.IsNullOrWhiteSpace(locale))return LanguageForLocale(locale.Split(':')[0]);
            }
#endif
            string culture=CultureInfo.CurrentUICulture.Name;
            if(culture.Length!=0)return LanguageForLocale(culture);
            return Application.systemLanguage.ToString() switch
            {
                "Russian" or "Ukrainian" or "Belarusian" or "Estonian" or "Latvian" or "Lithuanian" or
                "Kazakh" or "Kyrgyz" or "Uzbek" or "Tajik" or "Turkmen" or "Azerbaijani" or "Armenian" or "Georgian"=>"ru",
                _=>"en"
            };
        }
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] private static extern ushort GetUserDefaultUILanguage();
#endif
        public string KeyFor(string text){foreach(var item in strings)if(item.Value==text)return item.Key;foreach(var item in strings){int i=item.Value.IndexOf('{');if(i>0&&text.StartsWith(item.Value.Substring(0,i),StringComparison.Ordinal))return item.Key;}return "action";}
        public string Text(string key,params object[] arguments)
        {
            if(!strings.TryGetValue(key,out string format))throw new InvalidOperationException("Missing localization key: "+key);
            string value=arguments.Length==0?format:string.Format(culture,format,arguments);
            return LongStrings?value+new string(' ',2)+new string('·',value.Length/2):value;
        }
        public string Calendar(DateTimeOffset date)=>date.ToString(Language=="en"?"dd MMM yyyy HH:mm":"dd.MM.yyyy HH:mm",culture);
        private string FormatMoney(long cents,string format)=>(cents/100m).ToString(format,culture)+"\u00A0"+CurrencySign;
        public string Money(long cents)=>FormatMoney(cents,"N0");
        public string Wage(long cents)=>FormatMoney(cents,"N2");
    }
}
