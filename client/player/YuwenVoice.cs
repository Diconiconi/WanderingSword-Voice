using System.IO;

internal static class YuwenVoice {
    static readonly string PathName=Path.Combine(Preferences.Local,"yuwen-voice.txt");
    // Settings and player use atomic replacement. A temporarily busy file must
    // not unmute a player who has already read the saved off switch.
    static bool enabled=true;
    internal static bool Enabled {
        get {
            string value=Preferences.Get(PathName);
            if(value=="0")enabled=false;
            else if(value=="1" || !File.Exists(PathName))enabled=true;
            return enabled;
        }
    }
    internal static bool Toggle(){
        bool next=!Enabled;
        Preferences.Put(PathName,next?"1":"0");
        enabled=next;
        return next;
    }
}
