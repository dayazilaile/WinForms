using System;
using System.Collections.Generic;
using System.Globalization;

namespace WinForms
{
    public static class AutomationKeyboard
    {
        private static readonly Dictionary<string,int> Codes=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int,string> Names=new Dictionary<int,string>();
        private static readonly List<string> Choices=new List<string>();
        private static readonly List<int> ExtendedCodes=new List<int>();

        static AutomationKeyboard()
        {
            Add("CTRL",17,false,"CONTROL"); Add("ALT",18,false); Add("SHIFT",16,false); Add("WIN",91,true,"WINDOWS");
            Add("ENTER",13,false,"RETURN","回车"); Add("TAB",9,false,"制表"); Add("SPACE",32,false,"空格");
            Add("ESC",27,false,"ESCAPE","退出"); Add("BACKSPACE",8,false); Add("CAPSLOCK",20,false);
            Add("UP",38,true); Add("DOWN",40,true); Add("LEFT",37,true); Add("RIGHT",39,true);
            Add("DELETE",46,true); Add("INSERT",45,true); Add("HOME",36,true); Add("END",35,true);
            Add("PAGEUP",33,true); Add("PAGEDOWN",34,true); Add("PRINTSCREEN",44,true);
            Add("PAUSE",19,false); Add("SCROLLLOCK",145,false); Add("NUMLOCK",144,true);
            for(int vk=65;vk<=90;vk++) Add(((char)vk).ToString(),vk,false);
            for(int vk=48;vk<=57;vk++) Add(((char)vk).ToString(),vk,false);
            for(int i=1;i<=24;i++) Add("F"+i.ToString(CultureInfo.InvariantCulture),111+i,false);
            for(int i=0;i<=9;i++) Add("NUMPAD"+i.ToString(CultureInfo.InvariantCulture),96+i,false);
            Add("NUMPADMULTIPLY",106,false,"MULTIPLY"); Add("NUMPADADD",107,false,"ADD");
            Add("NUMPADSEPARATOR",108,false); Add("NUMPADSUBTRACT",109,false,"SUBTRACT");
            Add("NUMPADDECIMAL",110,false,"DECIMAL"); Add("NUMPADDIVIDE",111,true,"DIVIDE");
            Add("SEMICOLON",186,false,";"); Add("PLUS",187,false,"EQUALS","=");
            Add("COMMA",188,false,","); Add("MINUS",189,false,"-"); Add("PERIOD",190,false,".");
            Add("SLASH",191,false,"/"); Add("BACKTICK",192,false,"GRAVE");
            Add("LEFTBRACKET",219,false,"["); Add("BACKSLASH",220,false,"\\");
            Add("RIGHTBRACKET",221,false,"]"); Add("APOSTROPHE",222,false,"'");
            Add("VOLUME_MUTE",173,true); Add("VOLUME_DOWN",174,true); Add("VOLUME_UP",175,true);
            Add("MEDIA_NEXT",176,true); Add("MEDIA_PREVIOUS",177,true); Add("MEDIA_STOP",178,true);
            Add("MEDIA_PLAY_PAUSE",179,true);
        }

        private static void Add(string name,int code,bool extended,params string[] aliases)
        {
            Codes.Add(name,code);
            Names.Add(code,name);
            Choices.Add(name);
            if(extended) ExtendedCodes.Add(code);
            foreach(string alias in aliases) Codes.Add(alias,code);
        }

        public static string[] KeyNames { get { return Choices.ToArray(); } }

        public static string NameFor(int virtualKey)
        {
            string name;
            return Names.TryGetValue(virtualKey,out name)?name:null;
        }

        public static ushort[] Parse(string chord)
        {
            var codes=new List<ushort>();
            foreach(string part in (chord??"").Split('+')) {
                string key=part.Trim();
                int code;
                if(!Codes.TryGetValue(key,out code))
                    throw new ArgumentException("不支持的键盘按键："+(key.Length==0?"空键位（加号键请写 PLUS）":key));
                codes.Add((ushort)code);
            }
            return codes.ToArray();
        }

        internal static string ExtendedBridge {
            get {
                return "private static uint Extended(int vk) { switch(vk) { case "+
                    String.Join(": case ",ExtendedCodes)+": return 1u; default: return 0u; } }";
            }
        }
    }
}
