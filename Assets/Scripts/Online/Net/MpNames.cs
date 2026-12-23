// MpNames.cs — the racing-name rules the phone can check by itself, mirrored from Server/nakama/src/rules.ts, and the
// one-line text for every answer the server can give. Pure C#, no Unity.
//  * Shape(name): "" or why the name's shape is wrong (short, long, start, chars, double, end). Checked on the phone
//    as the player types, so a badly shaped name never costs a server call. Rude and reserved names, and whether a
//    name is free, are the server's call only: its lists can change without a game update.
//  * Key(name): the uniqueness key (lower case, _ and . dropped, look-alikes folded), the same as the server's.
//  * Say(why, days): the line the name screen shows for an answer.
// Keep Shape and Key in step with rules.ts: NetCheck compares them on a list of names.
using System.Text;

namespace F2Online
{
    public static class MpNames
    {
        public const int Min = 3, Max = 16;

        public static string Shape(string name)
        {
            if (name == null || name.Length < Min) return "short";
            if (name.Length > Max) return "long";
            if (!Letter(name[0])) return "start";
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (!(Letter(c) || (c >= '0' && c <= '9') || c == '_' || c == '.')) return "chars";
            }
            for (int i = 1; i < name.Length; i++)
                if (Sep(name[i]) && Sep(name[i - 1])) return "double";
            if (Sep(name[name.Length - 1])) return "end";
            return "";
        }

        public static string Key(string name)
        {
            var sb = new StringBuilder(name.Length);
            foreach (char ch in name)
            {
                if (Sep(ch)) continue;
                sb.Append(ch >= 'A' && ch <= 'Z' ? (char)(ch + 32) : ch);
            }
            string s = sb.ToString().Replace("rn", "m").Replace("vv", "w");
            sb.Length = 0;
            foreach (char ch in s)
                sb.Append(ch == '0' ? 'o' : (ch == '1' || ch == 'i' || ch == 'l') ? 'l' : ch);
            return sb.ToString();
        }

        // the player's team name (PlayerTeam.cs, Server/nakama/src/team.ts): 3 to 14 letters, digits and single spaces.
        // Whether it is free, rude or a real racing team's is the server's call; its list of real names is not in the game
        public const int TeamMin = 3, TeamMax = 14;
        public static string TeamShape(string name)
        {
            if (name == null || name.Length < TeamMin) return "short";
            if (name.Length > TeamMax) return "long";
            if (!Letter(name[0])) return "start";
            foreach (char c in name) if (!(Letter(c) || (c >= '0' && c <= '9') || c == ' ')) return "chars";
            if (name.Contains("  ") || name[name.Length - 1] == ' ') return "double";
            return "";
        }
        public static string SayTeam(string why)
        {
            switch (why)
            {
                case "": return "Saved. The name is yours";
                case "taken": return "Another player has that name";
                case "game": return "A rival team has that name";
                case "real": return "Real team names can't be used";
                case "chars": return "Letters, numbers and spaces only";
                case "double": return "One space between words";
                case "net": return "Saved on this phone. Checked when you go online";
                default: return Say(why);
            }
        }

        // what the name line says for an answer (why = "" means free)
        public static string Say(string why, int days = 0)
        {
            switch (why)
            {
                case "": return "Available";
                case "yours": return "This is your name";
                case "taken": return "Taken. Try one of these";
                case "short": return "At least 3 characters";
                case "long": return "16 characters at most";
                case "start": return "Start with a letter";
                case "chars": return "Letters, numbers, _ and . only";
                case "double": return "No two _ or . in a row";
                case "end": return "Can't end with _ or .";
                case "rude": return "Pick a cleaner name";
                case "reserved": return "That name is reserved";
                case "rate": return "Too fast. Wait a moment";
                case "wait": return days == 1 ? "You can change your name again tomorrow" : "You can change your name again in " + days + " days";
                case "net": return "No connection. Trying again";
                default: return "Can't use that name";
            }
        }

        static bool Letter(char c) { return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'); }
        static bool Sep(char c) { return c == '_' || c == '.'; }
    }
}
