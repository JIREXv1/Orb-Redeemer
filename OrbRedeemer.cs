using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Orb Auto-Redeemer")]
[assembly: System.Reflection.AssemblyDescription("Orb Auto-Redeemer")]
[assembly: System.Reflection.AssemblyCompany("JIREX/CODEX")]
[assembly: System.Reflection.AssemblyProduct("Orb Auto-Redeemer")]
[assembly: System.Reflection.AssemblyVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.3")]
[assembly: System.Runtime.InteropServices.ComVisible(false)]

namespace DiscordOrbRedeemer {
  static class Program {
    public const string ProductUrl = "https://discord.com/shop#itemSkuId=1298745361602449479";

    [STAThread]
    static void Main(string[] args) {
      if (args.Length == 1 && args[0] == "--self-test") Environment.Exit(SelfTest());
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      Application.Run(new MainForm());
    }

    static int SelfTest() {
      string error;
      bool ok =
        LinkParser.TryParse("https://discord.com/channels/@me/111111111111111111/222222222222222222", out error) &&
        !LinkParser.TryParse("https://discord.com/channels/123/456/789", out error) &&
        CreatorTests() &&
        AccountIdentity.TestPhoenixSwitch() &&
        AccountIdentity.TestNormalProfiles() &&
        ProcessFinder.TestsPass() &&
        RedemptionEngine.ReserveAllowsClaim(1000, 500) &&
        !RedemptionEngine.ReserveAllowsClaim(999, 500) &&
        !RedemptionEngine.ReserveAllowsClaim(500, 500) &&
        RedemptionEngine.ReserveAllowsClaim(1500, 500) &&
        RedemptionEngine.ReserveAllowsClaim(550, 0) &&
        RedemptionEngine.ReserveAllowsClaim(500, 0) &&
        !RedemptionEngine.ReserveAllowsClaim(499, 0);
      return ok ? 0 : 1;
    }

    static bool CreatorTests() {
      const string DiscordPath = @"C:\Users\Test\AppData\Local\Discord\app-1\Discord.exe";
      const string PhoenixPath = @"C:\Users\Test\AppData\Local\DiscordPhoenix\app\Discord.exe";
      return
        ProcessFinder.IsCandidate("Discord", "Discord", DiscordPath, ClientKind.Discord) &&
        ProcessFinder.IsCandidate("Discord", "Discord", PhoenixPath, ClientKind.Phoenix) &&
        !ProcessFinder.IsCandidate("Discord", "Discord", PhoenixPath, ClientKind.Discord);
    }

  }

  enum ClientKind { Auto, Discord, DiscordPTB, DiscordCanary, Phoenix }

  sealed class ImmediateNumericUpDown : NumericUpDown {
    bool synchronizing;

    protected override void OnTextChanged(EventArgs e) {
      base.OnTextChanged(e);
      if (synchronizing) return;
      decimal typed;
      if (!decimal.TryParse(Text, NumberStyles.Number, CultureInfo.CurrentCulture, out typed) ||
          typed < Minimum || typed > Maximum) return;
      try {
        synchronizing = true;
        Value = typed;
      } finally { synchronizing = false; }
    }

    public override void UpButton() {
      CommitTypedValue();
      base.UpButton();
    }

    public override void DownButton() {
      CommitTypedValue();
      base.DownButton();
    }

    protected override void OnLeave(EventArgs e) {
      CommitTypedValue();
      base.OnLeave(e);
    }

    void CommitTypedValue() {
      decimal typed;
      if (!decimal.TryParse(Text, NumberStyles.Number, CultureInfo.CurrentCulture, out typed)) return;
      Value = Math.Max(Minimum, Math.Min(Maximum, typed));
    }
  }

  static class LinkParser {
    static readonly Regex Dm = new Regex(
      @"^https://(?:ptb\.|canary\.)?discord(?:app)?\.com/channels/@me/([0-9]{10,25})/([0-9]{10,25})(?:[/?#].*)?$",
      RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool TryParse(string text, out string error) {
      text = (text ?? "").Trim();
      if (text.Length == 0) {
        error = "Paste the Discord message link.";
        return false;
      }
      if (text.IndexOf("/channels/@me/", StringComparison.OrdinalIgnoreCase) < 0) {
        error = "Unsupported link: it must be a DM message link containing @me.";
        return false;
      }
      if (!Dm.IsMatch(text)) {
        error = "Unsupported or incomplete Discord DM message link.";
        return false;
      }
      error = "Valid DM message-link format. Open it manually in the selected client; the exact 500-Orb card will be verified at Start.";
      return true;
    }
  }

  static class ProcessFinder {
    public static bool IsCandidate(string processName, string title, string imagePath, ClientKind kind) {
      string n = (processName ?? "").ToLowerInvariant(), t = (title ?? "").ToLowerInvariant(), p = (imagePath ?? "").ToLowerInvariant();
      bool phoenix = p.Contains("\\discordphoenix\\") || n.Contains("phoenix") || n.Contains("sunbird");
      bool ptb = p.Contains("discordptb") || n.Contains("discordptb") || t.Contains("discord ptb");
      bool canary = p.Contains("discordcanary") || n.Contains("discordcanary") || t.Contains("discord canary");
      if (kind == ClientKind.Discord) return n == "discord" && !phoenix && !ptb && !canary;
      if (kind == ClientKind.DiscordPTB) return ptb;
      if (kind == ClientKind.DiscordCanary) return canary;
      if (kind == ClientKind.Phoenix) return phoenix && n == "discord";
      return n == "discord" || ptb || canary || n.Contains("sunbird");
    }
    public static Process Find(ClientKind kind) {
      var matches = Process.GetProcesses().Where(process => {
        try {
          return
            process.Id != Process.GetCurrentProcess().Id &&
            IsCandidate(process.ProcessName, process.MainWindowTitle, ImagePath(process), kind);
        } catch {
          return false;
        }
      });

      return matches
        .OrderByDescending(process => WindowHandle(process) != IntPtr.Zero)
        .ThenByDescending(process =>
          kind == ClientKind.Auto &&
          ImagePath(process).IndexOf("\\DiscordPhoenix\\", StringComparison.OrdinalIgnoreCase) >= 0)
        .ThenByDescending(process => {
          try { return process.MainWindowTitle.Length; }
          catch { return 0; }
        })
        .FirstOrDefault();
    }

    public static List<Process> FindInteractiveClients() {
      return Process.GetProcesses().Where(process => {
        try {
          return process.Id != Process.GetCurrentProcess().Id &&
            IsCandidate(process.ProcessName, process.MainWindowTitle, ImagePath(process), ClientKind.Auto) &&
            WindowHandle(process) != IntPtr.Zero;
        } catch { return false; }
      }).GroupBy(process => process.Id).Select(group => group.First())
        .OrderBy(process => ClientLabel(process)).ThenBy(process => process.Id).ToList();
    }

    public static string ClientLabel(Process process) {
      string path = ImagePath(process);
      if (IsCandidate(process.ProcessName, process.MainWindowTitle, path, ClientKind.Phoenix)) return "Phoenix";
      if (IsCandidate(process.ProcessName, process.MainWindowTitle, path, ClientKind.DiscordPTB)) return "Discord PTB (UNTESTED)";
      if (IsCandidate(process.ProcessName, process.MainWindowTitle, path, ClientKind.DiscordCanary)) return "Discord Canary (UNTESTED)";
      return "Discord";
    }

    public static bool TestsPass() {
      return ClientLabelForTest("Discord", @"C:\Users\Test\AppData\Local\DiscordPhoenix\app\Discord.exe") == "Phoenix" &&
        ClientLabelForTest("DiscordPTB", @"C:\Users\Test\AppData\Local\DiscordPTB\DiscordPTB.exe") == "Discord PTB (UNTESTED)" &&
        ClientLabelForTest("Discord", @"C:\Users\Test\AppData\Local\Discord\Discord.exe") == "Discord";
    }

    static string ClientLabelForTest(string name, string path) {
      if (IsCandidate(name, "", path, ClientKind.Phoenix)) return "Phoenix";
      if (IsCandidate(name, "", path, ClientKind.DiscordPTB)) return "Discord PTB (UNTESTED)";
      if (IsCandidate(name, "", path, ClientKind.DiscordCanary)) return "Discord Canary (UNTESTED)";
      return "Discord";
    }

    public static string ImagePath(Process process) {
      IntPtr handle = OpenProcess(0x1000, false, process.Id);
      if (handle == IntPtr.Zero) return "";
      try {
        var path = new System.Text.StringBuilder(4096);
        int size = path.Capacity;
        return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : "";
      } finally {
        CloseHandle(handle);
      }
    }

    public static IntPtr WindowHandle(Process process) {
      try {
        if (process.MainWindowHandle != IntPtr.Zero) return process.MainWindowHandle;
      } catch {}

      IntPtr found = IntPtr.Zero;
      EnumWindows(delegate(IntPtr handle, IntPtr ignored) {
        uint processId;
        GetWindowThreadProcessId(handle, out processId);
        if (processId != (uint)process.Id || !IsWindowVisible(handle)) return true;
        found = handle;
        return false;
      }, IntPtr.Zero);
      return found;
    }

    delegate bool EnumWindowsProc(IntPtr handle, IntPtr value);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(
      IntPtr handle, uint flags, System.Text.StringBuilder path, ref int size);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc callback, IntPtr value);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr handle);
  }

  sealed class AccountInfo {
    public readonly string Key;
    public readonly string Display;

    public AccountInfo(string key, string display) {
      Key = key ?? "";
      Display = display ?? "Unknown";
    }
  }

  static class AccountIdentity {
    public static AccountInfo Resolve(Process process) {
      try {
        string image = ProcessFinder.ImagePath(process);
        IntPtr window = ProcessFinder.WindowHandle(process);
        if (window == IntPtr.Zero) {
          return Unverified("restore the client window");
        }
        string phoenixRoot = PhoenixRoot(image);
        List<SavedAccount> saved = phoenixRoot.Length == 0
          ? new List<SavedAccount>()
          : ReadSavedAccounts(Path.Combine(phoenixRoot, "accounts.json"));
        if (phoenixRoot.Length > 0) {
          AccountInfo active = ResolvePhoenixActiveAccount(phoenixRoot, saved);
          if (active != null) return active;
        }
        return ResolveFromUserPanel(window, saved);
      } catch {}
      return Unverified("identity unavailable");
    }

    static AccountInfo ResolvePhoenixActiveAccount(string phoenixRoot, List<SavedAccount> saved) {
      try {
        string preferences = Path.Combine(phoenixRoot, "device_prefs.json");
        if (!File.Exists(preferences)) return null;
        string preferencesJson = File.ReadAllText(preferences);
        string activeId = Field(preferencesJson, "desktop.main_account");
        if (activeId.Length == 0) {
          string heartbeat = Field(preferencesJson, "LAST_CLIENT_HEARTBEAT_SESSION");
          activeId = Field(heartbeat, "userId");
        }
        if (activeId.Length == 0) {
          return null;
        }
        SavedAccount account = saved.FirstOrDefault(candidate => candidate.Id == activeId);
        if (account == null) {
          return new AccountInfo(activeId, "Username: unavailable | Name: unavailable | ID: " + activeId);
        }
        string profileName = account.Display.Length > 0 ? account.Display : account.Username;
        string shown = "Username: @" + account.Username + " | Name: " + profileName;
        return new AccountInfo(activeId, shown);
      } catch {
        return null;
      }
    }

    static AccountInfo ResolveFromUserPanel(IntPtr window, List<SavedAccount> saved) {
      try {
        AutomationElement root = AutomationElement.FromHandle(window);
        AutomationElement[] all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
          .Cast<AutomationElement>().ToArray();
        AutomationElement settings = all.FirstOrDefault(element =>
          SafeName(element).Equals("User Settings", StringComparison.OrdinalIgnoreCase));
        if (settings == null) {
          return Unverified("open the main Discord window");
        }
        AutomationElement profileMarker = all.FirstOrDefault(element =>
          SafeName(element).Equals("Manage profile and status", StringComparison.OrdinalIgnoreCase));
        if (profileMarker == null) {
          return Unverified("profile controls unavailable");
        }

        AutomationElement profileScope = null;
        AutomationElement current = profileMarker;
        for (int level = 0; level < 10 && current != null; level++) {
          try { current = TreeWalker.ControlViewWalker.GetParent(current); }
          catch { current = null; }
          if (current == null) break;
          try { if (Automation.Compare(current, root)) break; }
          catch { break; }
          AutomationElement[] descendants;
          try {
            descendants = current.FindAll(TreeScope.Descendants, Condition.TrueCondition)
              .Cast<AutomationElement>().ToArray();
          } catch { continue; }
          bool containsProfile = descendants.Any(element =>
            SafeName(element).Equals("Manage profile and status", StringComparison.OrdinalIgnoreCase));
          bool containsSettings = descendants.Any(element =>
            SafeName(element).Equals("User Settings", StringComparison.OrdinalIgnoreCase));
          if (containsProfile && containsSettings) {
            profileScope = current;
            break;
          }
        }
        if (profileScope == null) {
          return Unverified("profile container ambiguous");
        }

        AutomationElement[] profileElements = profileScope.FindAll(TreeScope.Descendants, Condition.TrueCondition)
          .Cast<AutomationElement>().ToArray();
        var names = profileElements.Select(SafeName).Where(name => name.Length > 0)
          .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var semanticTexts = profileElements.SelectMany(SemanticTexts).Where(value => value.Length > 0)
          .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        AccountInfo matched = MatchCandidates(saved, semanticTexts);
        if (matched != null) return matched;

        string semanticUsername = null;
        foreach (string name in semanticTexts) {
          Match username = Regex.Match(name, @"@([a-z0-9_.]{2,32})(?:\s|$)", RegexOptions.IgnoreCase);
          if (!username.Success) username = Regex.Match(name,
            @"username\s*:?\s*([a-z0-9_.]{2,32})(?:\s|$)", RegexOptions.IgnoreCase);
          if (username.Success) {
            semanticUsername = username.Groups[1].Value;
            break;
          }
        }
        AccountInfo profile = AccountFromProfileNames(names, true, true, semanticUsername);
        if (profile != null) return profile;
        return Unverified("username not exposed by the user panel");
      } catch {
        return Unverified("identity unavailable");
      }
    }

    public static bool TestPhoenixSwitch() {
      var saved = new List<SavedAccount> {
        new SavedAccount("111111111111111111", "first_user", "First"),
        new SavedAccount("222222222222222222", "second_user", "Second")
      };
      AccountInfo first = MatchCandidates(saved, new List<string> { "First", "User Settings" });
      AccountInfo second = MatchCandidates(saved, new List<string> { "Second", "User Settings" });
      return first != null && second != null &&
        first.Key == "111111111111111111" && second.Key == "222222222222222222" &&
        first.Key != second.Key;
    }

    public static bool TestNormalProfiles() {
      AccountInfo first = AccountFromProfileNames(new List<string> {
        "User status and settings", "Manage profile and status", "Example One", "Do Not Disturb", "Mute", "User Settings"
      }, true, false);
      AccountInfo second = AccountFromProfileNames(new List<string> {
        "User status and settings", "Manage profile and status", "Example Two", "example_user", "Mute", "User Settings"
      }, true, false);
      return first != null && second != null && first.Key == "ui:example one" && second.Key == "ui:example_user";
    }

    static AccountInfo AccountFromProfileNames(List<string> names, bool immediateFallback, bool persistMapping,
      string semanticUsername = null) {
      int marker = names.FindIndex(name =>
        name.Equals("Manage profile and status", StringComparison.OrdinalIgnoreCase));
      if (marker < 0) return null;

      var candidates = new List<string>();
      for (int index = marker + 1; index < names.Count && index <= marker + 4; index++) {
        string name = names[index].Trim();
        if (IsProfileBoundary(name)) break;
        if (name.Length > 0 && name.Length <= 64) candidates.Add(name);
      }
      if (candidates.Count == 0) return null;

      string profileName = candidates[0];
      string username = !string.IsNullOrWhiteSpace(semanticUsername) ? semanticUsername :
        candidates.Skip(1).LastOrDefault(name =>
          Regex.IsMatch(name, @"^[a-z0-9_.]{2,32}$", RegexOptions.IgnoreCase));
      if (username == null) username = profileName.ToLowerInvariant();
      string keyPart = Normalized(username).ToLowerInvariant();
      if (keyPart.Length == 0) return null;
      string shown = "Username: @" + username + " | Name: " + profileName;
      return new AccountInfo("ui:" + keyPart, shown);
    }

    static IEnumerable<string> SemanticTexts(AutomationElement element) {
      var values = new List<string>();
      try { values.Add(element.Current.Name ?? ""); } catch {}
      try { values.Add(element.Current.HelpText ?? ""); } catch {}
      try { values.Add(element.Current.ItemStatus ?? ""); } catch {}
      try { values.Add(element.Current.AutomationId ?? ""); } catch {}
      try {
        object pattern;
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
          values.Add(((ValuePattern)pattern).Current.Value ?? "");
      } catch {}
      return values;
    }

    static bool IsProfileBoundary(string name) {
      string[] boundaries = {
        "Online", "Idle", "Do Not Disturb", "Invisible", "Offline", "Mute", "Unmute",
        "Input Options", "Deafen", "Output Options", "User Settings", "Switch Accounts", "Copy User ID"
      };
      return boundaries.Any(value => value.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    static AccountInfo MatchCandidates(List<SavedAccount> saved, List<string> names) {
      foreach (SavedAccount account in saved) {
        bool found = names.Any(name =>
          Normalized(name).Equals(Normalized(account.Username), StringComparison.OrdinalIgnoreCase) ||
          Normalized(name).Equals(Normalized(account.Display), StringComparison.OrdinalIgnoreCase) ||
          name.IndexOf("@" + account.Username, StringComparison.OrdinalIgnoreCase) >= 0);
        if (!found) continue;
        string profileName = account.Display.Length > 0 ? account.Display : account.Username;
        string shown = "Username: @" + account.Username + " | Name: " + profileName;
        return new AccountInfo(account.Id, shown);
      }
      return null;
    }

    static List<SavedAccount> ReadSavedAccounts(string jsonPath) {
      var result = new List<SavedAccount>();
      if (!File.Exists(jsonPath)) return result;
      string json = File.ReadAllText(jsonPath);
      foreach (Match objectMatch in Regex.Matches(json, @"\{[^{}]*\}")) {
        string record = objectMatch.Value;
        string id = Field(record, "id");
        string username = Field(record, "username");
        if (id.Length > 0 && username.Length > 0) {
          result.Add(new SavedAccount(id, username, Field(record, "global_name")));
        }
      }
      return result;
    }

    static string PhoenixRoot(string image) {
      if (image.IndexOf("\\DiscordPhoenix\\", StringComparison.OrdinalIgnoreCase) < 0) return "";
      DirectoryInfo app = Directory.GetParent(image);
      return app != null && app.Parent != null ? app.Parent.FullName : "";
    }

    static string Normalized(string value) {
      return (value ?? "").Trim().TrimStart('@');
    }

    static AccountInfo Unverified(string reason) {
      return new AccountInfo("", "Username: unavailable | Name: unavailable (" + reason + ")");
    }

    static string SafeName(AutomationElement element) {
      try { return element.Current.Name ?? ""; }
      catch { return ""; }
    }

    static bool SafeOffscreen(AutomationElement element) {
      try { return element.Current.IsOffscreen; }
      catch { return true; }
    }

    static string Field(string json, string key) {
      Match match = Regex.Match(
        json,
        "\\\"" + Regex.Escape(key) + "\\\"\\s*:\\s*(?:\\\"(?<s>(?:\\\\.|[^\\\"\\\\])*)\\\"|(?<n>[0-9]+))",
        RegexOptions.IgnoreCase);
      if (!match.Success) return "";
      return match.Groups["s"].Success ? Decode(match.Groups["s"].Value) : match.Groups["n"].Value;
    }

    static string Decode(string value) {
      return Regex.Replace(
          value,
          @"\\u([0-9a-fA-F]{4})",
          match => ((char)int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString())
        .Replace("\\\"", "\"")
        .Replace("\\\\", "\\");
    }

    sealed class SavedAccount {
      public readonly string Id;
      public readonly string Username;
      public readonly string Display;

      public SavedAccount(string id, string username, string display) {
        Id = id ?? "";
        Username = username ?? "";
        Display = display ?? "";
      }
    }
  }

  static class FileLogger {
    static readonly object Gate = new object();
    static readonly string PathName = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs.log");
    public static string LogPath { get { return PathName; } }

    public static void StartSession() {
      Info("SESSION", "Application started. Version=" + Application.ProductVersion +
        "; DefaultMode=DRY_RUN; RealModeRequiresExplicitOptionsAndConfirmation=true; Process=" +
        Process.GetCurrentProcess().Id + "; OS=" + Environment.OSVersion + "; CLR=" + Environment.Version);
    }

    public static void Info(string area, string message) { Write("INFO", area, message); }

    public static void Required(string area, string message) {
      try {
        lock (Gate) {
          string line = DateTime.UtcNow.ToString("o") + " [REQUIRED] [" + area + "] " +
            (message ?? "").Replace("\r", " ").Replace("\n", " ") + Environment.NewLine;
          byte[] bytes = Encoding.UTF8.GetBytes(line);
          using (var stream = new FileStream(PathName, FileMode.Append, FileAccess.Write, FileShare.Read)) {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
          }
        }
      } catch {}
    }

    static void Write(string level, string area, string message) {
      try {
        lock (Gate) {
          File.AppendAllText(PathName, DateTime.UtcNow.ToString("o") + " [" + level + "] [" + area + "] " +
            (message ?? "").Replace("\r", " ").Replace("\n", " ") + Environment.NewLine);
        }
      } catch {}
    }
  }

  static class RedemptionJournal {
    public static void WriteRequired(string runId, int cycle, string stage, string detail) {
      FileLogger.Required("TRANSACTION", "runId=" + runId + "; cycle=" + cycle +
        "; stage=" + stage + "; " + detail);
    }
  }

  static class UiText {
    public static void EnableSelectAll(TextBoxBase box) {
      box.ShortcutsEnabled = true;
      box.KeyDown += delegate(object sender, KeyEventArgs args) {
        if (args.Control && args.KeyCode == Keys.A) {
          ((TextBoxBase)sender).SelectAll();
          args.SuppressKeyPress = true;
          args.Handled = true;
        }
      };
    }
  }

  sealed class ReadMeForm : Form {
    public ReadMeForm() {
      Text = "Read Me Prior to Running Auto-Redemption";
      Size = new Size(720, 650);
      MinimumSize = new Size(620, 520);
      StartPosition = FormStartPosition.CenterParent;
      BackColor = Color.FromArgb(35, 39, 42);
      ForeColor = Color.White;
      Font = new Font("Segoe UI", 10F);

      var text = new RichTextBox {
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Color.FromArgb(35, 39, 42),
        ForeColor = Color.Gainsboro,
        Font = new Font("Segoe UI", 10F),
        Text =
          "IMPORTANT RISK NOTICE\n\n" +
          "No one but you is responsible for what happens to your Discord account. Any form of automation carries risk, especially automation involving Nitro, Orbs, or account purchases. Use this software only if you accept that risk.\n\n" +
          "RUN MODES\n\n" +
          "• Dry Run is the default. It opens \"Redeem 500\", verifies \"Claim with Orbs\", and closes checkout without spending Orbs.\n" +
          "• REAL redemption must be enabled under \"Options\" and confirmed again when Start is pressed.\n" +
          "• \"Leave at least\" is a post-purchase reserve. With 500 selected, a balance of 1,000 may claim once; 999 may not claim. The balance and Claim control are read twice before every purchase.\n" +
          "• \"Discord\" or \"Phoenix\" must be set to English.\n" +
          "• \"PTB\" and \"Canary\" support is marked \"UNTESTED\".\n\n" +
          "BEFORE STARTING\n\n" +
          "• Run exactly the Discord client and account you intend to use. If several clients are running, select the exact client in the dropdown.\n" +
          "• Send the exact \"1-Day Nitro Credit\" URL in a direct message. Server-channel links are unsupported.\n" +
          "• Right-click that message, choose \"Copy Message Link\", and paste its \"/channels/@me/\" link into this program.\n" +
          "• Open that DM message yourself in the selected Discord client before pressing Start. This program never launches or navigates Discord.\n" +
          "• Confirm the displayed username and profile name are the intended account.\n" +
          "• Keep Discord/Phoenix open and do not switch accounts during a run.\n\n" +
          "WHILE RUNNING\n\n" +
          "• The app never clicks screen coordinates. It uses exact English accessibility controls and semantic modal evidence.\n" +
          "• During ordinary operation, mouse movement or loss of Discord focus pauses before another action and shows a five-second stillness countdown.\n" +
          "• After Claim has been invoked, mandatory completion cleanup takes priority: it waits for the exact success banner and invokes only its wide bottom \"Close\" button.\n" +
          "• Press \"Stop\" whenever you do not want another redemption. If Claim was already invoked, mandatory cleanup still detects \"Nitro Credit Acquired\" and presses its wide bottom \"Close\" button; it never substitutes the banner X.\n\n" +
          "DIAGNOSTICS\n\n" +
          "• Everything the program does is logged to logs.log in the same folder as the EXE.\n" +
          "• logs.log contains no Discord profile name, username, user ID, message link, or token. It records only what the Orb Redeemer itself does.\n" +
          "• Clearing the visible console never deletes logs.log.\n\n" +
          "SUPPORT\n\n" +
          "If you encounter any issue, bug, or unexpected behavior, send logs.log to JIREX and describe what happened.\n"
      };
      UiText.EnableSelectAll(text);
      text.SetBounds(24, 22, 654, 530);
      text.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
      Controls.Add(text);

      var supportLink = new LinkLabel {
        Text = "Send it to JIREX",
        LinkColor = Color.DeepSkyBlue,
        ActiveLinkColor = Color.LightSkyBlue,
        VisitedLinkColor = Color.DeepSkyBlue,
        AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft
      };
      supportLink.SetBounds(24, 566, 220, 38);
      supportLink.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
      supportLink.LinkClicked += delegate {
        try {
          Clipboard.SetText("@jirex");
          Process.Start("https://discord.com/users/635038874497843211");
        } catch (Exception ex) {
          MessageBox.Show("Could not open JIREX's Discord profile. Username @jirex was copied.\n\n" + ex.Message,
            "Open Discord profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
      };
      Controls.Add(supportLink);

      var close = new Button {
        Text = "I Understand - Close",
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(88, 101, 242),
        ForeColor = Color.White,
        DialogResult = DialogResult.OK
      };
      close.SetBounds(478, 566, 200, 38);
      close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
      Controls.Add(close);
      AcceptButton = close;
      CancelButton = close;
    }
  }

  sealed class OptionsForm : Form {
    readonly CheckBox realMode = new CheckBox();
    readonly NumericUpDown reserve = new ImmediateNumericUpDown();
    readonly NumericUpDown maximumClaims = new ImmediateNumericUpDown();

    public bool RealRedemptionEnabled { get; private set; }
    public long OrbsToLeave { get; private set; }
    public int MaximumClaims { get; private set; }

    public OptionsForm(bool realEnabled, long orbsToLeave, int maximumClaimsValue) {
      Text = "Redemption Options";
      Size = new Size(540, 330);
      MinimumSize = new Size(540, 330);
      MaximumSize = new Size(540, 330);
      StartPosition = FormStartPosition.CenterParent;
      BackColor = Color.FromArgb(35, 39, 42);
      ForeColor = Color.White;
      Font = new Font("Segoe UI", 10F);

      var heading = new Label {
        Text = "Run mode and Orb reserve",
        Font = new Font("Segoe UI", 14F, FontStyle.Bold),
        AutoSize = false
      };
      heading.SetBounds(22, 18, 480, 34);
      Controls.Add(heading);

      realMode.Text = "Enable REAL redemption (spends Orbs)";
      realMode.Checked = realEnabled;
      realMode.ForeColor = Color.Salmon;
      realMode.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
      realMode.SetBounds(25, 68, 470, 30);
      Controls.Add(realMode);

      var reserveLabel = new Label { Text = "Leave at least this many Orbs:", AutoSize = false };
      reserveLabel.SetBounds(25, 118, 250, 28);
      Controls.Add(reserveLabel);

      reserve.Minimum = 0;
      reserve.Maximum = 1000000000;
      reserve.Increment = 500;
      reserve.ThousandsSeparator = true;
      reserve.Value = Math.Max(0, Math.Min(1000000000, orbsToLeave));
      reserve.SetBounds(280, 115, 210, 30);
      Controls.Add(reserve);

      var maximumLabel = new Label { Text = "Maximum successful claims this run:", AutoSize = false };
      maximumLabel.SetBounds(25, 153, 275, 28);
      Controls.Add(maximumLabel);

      maximumClaims.Minimum = 1;
      maximumClaims.Maximum = 1000;
      maximumClaims.Value = Math.Max(1, Math.Min(1000, maximumClaimsValue));
      maximumClaims.SetBounds(330, 150, 160, 30);
      Controls.Add(maximumClaims);

      var explanation = new Label {
        Text = "Before every Claim, the balance is read twice. A 500-Orb claim is blocked if it would leave fewer Orbs than this reserve. Set 0 to spend as much as possible.",
        AutoSize = false,
        ForeColor = Color.LightGray
      };
      explanation.SetBounds(25, 190, 465, 40);
      Controls.Add(explanation);

      var cancel = new Button {
        Text = "Cancel", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(54, 57, 63), ForeColor = Color.White
      };
      cancel.SetBounds(205, 235, 110, 38);
      Controls.Add(cancel);

      var save = new Button {
        Text = "Save Options", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(88, 101, 242), ForeColor = Color.White
      };
      save.SetBounds(330, 235, 160, 38);
      save.Click += delegate {
        RealRedemptionEnabled = realMode.Checked;
        OrbsToLeave = (long)reserve.Value;
        MaximumClaims = (int)maximumClaims.Value;
      };
      Controls.Add(save);
      AcceptButton = save;
      CancelButton = cancel;
    }
  }

  sealed class MainForm : Form {

    readonly Button clientSelector = new Button();
    readonly ContextMenuStrip clientMenu = new ContextMenuStrip();
    readonly Label processStatus = new Label();
    readonly Label accountStatus = new Label();
    readonly Label orbBalance = new Label();
    readonly TextBox messageLink = new TextBox();
    readonly Label linkValidation = new Label();
    readonly NumericUpDown minDelay = new ImmediateNumericUpDown();
    readonly NumericUpDown maxDelay = new ImmediateNumericUpDown();
    readonly Button reserveButton = new Button();
    readonly Button stopButton = new Button();
    readonly Label phase = new Label();
    readonly TextBox log = new TextBox();
    readonly System.Windows.Forms.Timer detector = new System.Windows.Forms.Timer();
    readonly Label activityStatus = new Label();
    readonly Button readMeButton = new Button();
    readonly Button optionsButton = new Button();
    readonly Button clearConsoleButton = new Button();
    readonly Label modeBanner = new Label();

    Process selected;
    RedemptionEngine engine;
    string accountKey = "";
    bool identityInitialized;
    bool currentIdentityVerified;
    int selectedClientId;
    string lastDetectionSummary = "";
    string lastLinkResult = "";
    string lastClientSnapshot = "";
    int backgroundDetectionActive;
    long? lastObservedBalance;
    bool realRedemptionEnabled;
    long orbsToLeave = 500;
    int maximumClaims = 1;

    public MainForm() {
      Text = "1-Day Nitro Orb Redeemer";
      Size = new Size(920, 720);
      MinimumSize = new Size(920, 660);
      StartPosition = FormStartPosition.CenterScreen;
      Font = new Font("Segoe UI", 9F);
      BackColor = Color.FromArgb(35, 39, 42);
      ForeColor = Color.White;

      BuildHeader();
      BuildControls();
      FileLogger.StartSession();

      modeBanner.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
      modeBanner.TextAlign = ContentAlignment.MiddleCenter;
      modeBanner.SetBounds(420, 122, 460, 30);
      modeBanner.Anchor = AnchorStyles.Top | AnchorStyles.Right;
      Controls.Add(modeBanner);
      modeBanner.BringToFront();
      UpdateModeUi();

      detector.Interval = 5000;
      detector.Tick += delegate {
        if (engine != null) return;
        RefreshClientChoices();
        QueueBackgroundIdentityRefresh();
      };
      detector.Start();

      DetectClientAndAccount();
      FormClosing += delegate {
        if (engine != null) engine.Stop();
      };
    }

    void BuildHeader() {
      var title = MakeLabel("Discord / Phoenix Orb Redeemer", 18, true);
      title.SetBounds(24, 14, 500, 36);
      Controls.Add(title);

      orbBalance.Text = "Current Orbs: Not read yet";
      orbBalance.TextAlign = ContentAlignment.MiddleRight;
      orbBalance.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
      orbBalance.ForeColor = Color.LightSkyBlue;
      orbBalance.SetBounds(600, 15, 280, 34);
      orbBalance.Anchor = AnchorStyles.Top | AnchorStyles.Right;
      Controls.Add(orbBalance);

      var choose = MakeLabel("Discord client:", 9, false);
      choose.SetBounds(25, 62, 95, 26);
      Controls.Add(choose);

      clientSelector.Text = "Select a client...  ▼";
      clientSelector.TextAlign = ContentAlignment.MiddleLeft;
      clientSelector.FlatStyle = FlatStyle.Flat;
      clientSelector.BackColor = Color.FromArgb(54, 57, 63);
      clientSelector.ForeColor = Color.White;
      clientSelector.SetBounds(120, 59, 230, 29);
      clientSelector.Click += delegate {
        RefreshClientChoices();
        clientMenu.Show(clientSelector, new Point(0, clientSelector.Height));
      };
      Controls.Add(clientSelector);

      processStatus.SetBounds(370, 55, 510, 22);
      processStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      processStatus.ForeColor = Color.Gold;
      Controls.Add(processStatus);

      accountStatus.SetBounds(370, 79, 510, 22);
      accountStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      accountStatus.ForeColor = Color.LightSkyBlue;
      accountStatus.Font = new Font(Font, FontStyle.Bold);
      Controls.Add(accountStatus);
    }

    void BuildControls() {
      var productHeading = MakeLabel("1-Day Nitro Credit link", 12, true);
      productHeading.SetBounds(24, 125, 330, 28);
      Controls.Add(productHeading);

      var copy = MakeButton("Copy 500-Orb Redemption URL");
      copy.SetBounds(24, 160, 245, 38);
      copy.Click += delegate {
        Clipboard.SetText(Program.ProductUrl);
        Append("Copied the exact 1-Day Nitro Credit URL. Send it in a DM if needed.");
      };
      Controls.Add(copy);

      var arrow = MakeLabel("→", 20, true);
      arrow.TextAlign = ContentAlignment.MiddleCenter;
      arrow.ForeColor = Color.LightSkyBlue;
      arrow.SetBounds(275, 160, 34, 38);
      Controls.Add(arrow);

      var productUrl = new TextBox();
      productUrl.ReadOnly = true;
      productUrl.Text = Program.ProductUrl;
      productUrl.BackColor = Color.FromArgb(20, 22, 24);
      productUrl.ForeColor = Color.Gainsboro;
      productUrl.BorderStyle = BorderStyle.FixedSingle;
      productUrl.SetBounds(315, 166, 565, 27);
      productUrl.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      UiText.EnableSelectAll(productUrl);
      Controls.Add(productUrl);

      var linkHeading = MakeLabel("DM message link", 12, true);
      linkHeading.SetBounds(24, 218, 155, 28);
      Controls.Add(linkHeading);

      var linkHelp = MakeLabel("Paste the DM link, then open that message yourself in the selected client before Start.", 9, false);
      linkHelp.ForeColor = Color.LightGray;
      linkHelp.SetBounds(185, 221, 695, 24);
      Controls.Add(linkHelp);

      messageLink.BackColor = Color.FromArgb(20, 22, 24);
      messageLink.ForeColor = Color.White;
      messageLink.BorderStyle = BorderStyle.FixedSingle;
      messageLink.SetBounds(24, 252, 856, 29);
      messageLink.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      messageLink.TextChanged += delegate { ValidateMessageLink(); };
      SetCue(messageLink, "https://discord.com/channels/@me/CHANNEL_ID/MESSAGE_ID");
      Controls.Add(messageLink);

      linkValidation.SetBounds(24, 288, 856, 25);
      linkValidation.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      Controls.Add(linkValidation);

      AddCompactNumber("Minimum delay between cycles", minDelay, 24, 324, 3);
      AddCompactNumber("Maximum delay between cycles", maxDelay, 460, 324, 8);

      reserveButton.FlatStyle = FlatStyle.Flat;
      reserveButton.BackColor = Color.FromArgb(88, 101, 242);
      reserveButton.ForeColor = Color.White;
      reserveButton.Enabled = false;
      reserveButton.SetBounds(24, 365, 675, 46);
      reserveButton.Click += delegate { BeginRedemption(); };
      Controls.Add(reserveButton);
      UpdateReserveButtonText();

      stopButton.Text = "Stop Dry Run";
      stopButton.FlatStyle = FlatStyle.Flat;
      stopButton.BackColor = Color.FromArgb(180, 60, 60);
      stopButton.ForeColor = Color.White;
      stopButton.Enabled = false;
      stopButton.SetBounds(714, 365, 166, 46);
      stopButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
      stopButton.Click += delegate { if (engine != null) engine.Stop(); };
      Controls.Add(stopButton);

      phase.Text = "Idle";
      phase.ForeColor = Color.LightSkyBlue;
      phase.SetBounds(24, 424, 856, 28);
      phase.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
      Controls.Add(phase);

      log.Multiline = true;
      log.ReadOnly = true;
      log.ScrollBars = ScrollBars.Vertical;
      log.BackColor = Color.FromArgb(20, 22, 24);
      log.ForeColor = Color.Gainsboro;
      log.SetBounds(24, 454, 856, 160);
      log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
      UiText.EnableSelectAll(log);
      Controls.Add(log);

      readMeButton.Text = "Read Me Prior to Running Auto-Redemption";
      readMeButton.FlatStyle = FlatStyle.Flat;
      readMeButton.BackColor = Color.FromArgb(54, 57, 63);
      readMeButton.ForeColor = Color.White;
      readMeButton.SetBounds(164, 628, 330, 34);
      readMeButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
      readMeButton.Click += delegate { using (var readMe = new ReadMeForm()) readMe.ShowDialog(this); };
      Controls.Add(readMeButton);

      optionsButton.Text = "Options";
      optionsButton.FlatStyle = FlatStyle.Flat;
      optionsButton.BackColor = Color.FromArgb(54, 57, 63);
      optionsButton.ForeColor = Color.White;
      optionsButton.SetBounds(24, 628, 130, 34);
      optionsButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
      optionsButton.Click += delegate { ShowOptions(); };
      Controls.Add(optionsButton);

      clearConsoleButton.Text = "Clear Console";
      clearConsoleButton.FlatStyle = FlatStyle.Flat;
      clearConsoleButton.BackColor = Color.FromArgb(54, 57, 63);
      clearConsoleButton.ForeColor = Color.White;
      clearConsoleButton.SetBounds(740, 628, 140, 34);
      clearConsoleButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
      clearConsoleButton.Click += delegate {
        log.Clear();
        FileLogger.Info("UI", "Visible console cleared by the user; logs.log was preserved.");
      };
      Controls.Add(clearConsoleButton);

      activityStatus.Text = "Ready";
      activityStatus.ForeColor = Color.Orange;
      activityStatus.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
      activityStatus.TextAlign = ContentAlignment.MiddleRight;
      activityStatus.SetBounds(505, 628, 225, 34);
      activityStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
      Controls.Add(activityStatus);
    }

    void UpdateReserveButtonText() {
      reserveButton.Text = realRedemptionEnabled
        ? "Start REAL Redemption — Max " + maximumClaims + "; Leave At Least " + orbsToLeave.ToString("N0") + " Orbs"
        : "Start Continuous Dry Run — Verify Checkout, Never Claim";
    }

    void UpdateModeUi() {
      modeBanner.Text = realRedemptionEnabled
        ? "REAL REDEMPTION ENABLED — CLAIMS WILL SPEND ORBS"
        : "DRY RUN ONLY — Claim with Orbs is detected but never clicked";
      modeBanner.ForeColor = realRedemptionEnabled ? Color.Salmon : Color.Gold;
      stopButton.Text = realRedemptionEnabled ? "Stop Redemption" : "Stop Dry Run";
      UpdateReserveButtonText();
    }

    void ShowOptions() {
      if (engine != null) return;
      using (var options = new OptionsForm(realRedemptionEnabled, orbsToLeave, maximumClaims)) {
        if (options.ShowDialog(this) != DialogResult.OK) return;
        realRedemptionEnabled = options.RealRedemptionEnabled;
        orbsToLeave = Math.Max(0, options.OrbsToLeave);
        maximumClaims = Math.Max(1, options.MaximumClaims);
        FileLogger.Info("OPTIONS", "Mode=" + (realRedemptionEnabled ? "REAL" : "DRY_RUN") +
          "; LeaveAtLeast=" + orbsToLeave + "; MaximumClaims=" + maximumClaims + ".");
        UpdateModeUi();
      }
    }

    void ValidateMessageLink() {
      string result;
      bool valid = LinkParser.TryParse(messageLink.Text, out result);
      linkValidation.Text = result;
      linkValidation.ForeColor = valid ? Color.LightGreen : Color.Salmon;
      if (result != lastLinkResult) {
        FileLogger.Info("LINK", result + "; ValuePresent=" + (messageLink.Text.Trim().Length > 0));
        lastLinkResult = result;
      }
      if (!stopButton.Enabled) {
        reserveButton.Enabled = valid;
      }
    }

    void BeginRedemption() {
      string validationError;
      if (!LinkParser.TryParse(messageLink.Text, out validationError)) {
        MessageBox.Show(validationError);
        messageLink.Focus();
        return;
      }

      if (selected == null) {
        MessageBox.Show("The selected Discord client is not open.");
        return;
      }
      if (!currentIdentityVerified) {
        string clientName = selected == null ? "Discord" : ProcessFinder.ClientLabel(selected);
        MessageBox.Show("The active account could not be verified from " + clientName + "'s accessibility tree. " +
          "Make sure that client's main window exists and its user panel has loaded.");
        return;
      }
      if (!LinkParser.TryParse(messageLink.Text, out validationError)) {
        MessageBox.Show("The account changed. Paste a DM message link for the account now displayed.");
        messageLink.Focus();
        return;
      }
      if (maxDelay.Value < minDelay.Value) {
        MessageBox.Show("Maximum delay must be at least the minimum delay.");
        return;
      }
      if (realRedemptionEnabled) {
        string confirmation = "REAL REDEMPTION WILL SPEND ORBS.\n\n" +
          "Client: " + ProcessFinder.ClientLabel(selected) + " (PID " + selected.Id + ")\n" +
          accountStatus.Text + "\n" +
          "Each claim costs 500 Orbs.\n" +
          "Maximum successful claims this run: " + maximumClaims + ".\n" +
          "The app will stop before a claim that would leave fewer than " + orbsToLeave.ToString("N0") + " Orbs.\n\n" +
          "Every irreversible stage is synchronously recorded in logs.log.\n\n" +
          "Start REAL redemption?";
        if (MessageBox.Show(this, confirmation, "Confirm REAL redemption",
          MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) {
          FileLogger.Info("SAFETY", "User declined the REAL redemption confirmation.");
          return;
        }
      }
      engine = new RedemptionEngine(selected, Handle, (int)minDelay.Value, (int)maxDelay.Value,
        realRedemptionEnabled, orbsToLeave, maximumClaims,
        Append, UpdateState, ShowDiagnosticAlert, Finished);

      reserveButton.Enabled = false;
      stopButton.Enabled = true;
      optionsButton.Enabled = false;
      activityStatus.Text = "Actively Redeeming...";
      activityStatus.ForeColor = Color.LimeGreen;
      Append("Selected " + ProcessFinder.ClientLabel(selected) +
        "; delay=" + minDelay.Value + "-" + maxDelay.Value + " seconds.");
      Append("Discord navigation is disabled. The selected client will be restored, focused, and held always-on-top throughout the active run.");
      Append("Any mouse movement or loss of Discord focus/topmost state pauses all actions, foregrounds this safety window, and starts a live five-second stillness countdown.");
      Append(realRedemptionEnabled
        ? "REAL redemption started. Maximum claims=" + maximumClaims + ". Each balance is read twice before Claim; the run will never cross the " + orbsToLeave.ToString("N0") + "-Orb reserve."
        : "Continuous dry run started. Every cycle opens Redeem 500, inspects Claim with Orbs, closes checkout, and never invokes Claim.");
      engine.Start();
    }

    void Finished() {
      if (InvokeRequired) {
        BeginInvoke(new Action(Finished));
        return;
      }
      engine = null;
      activityStatus.Text = "Ready";
      activityStatus.ForeColor = Color.Orange;
      phase.Text = "Idle";
      stopButton.Enabled = false;
      optionsButton.Enabled = true;
      FileLogger.Info("STATE", "Redemption engine stopped; UI returned to Idle." +
        (lastObservedBalance.HasValue ? " LastObservedOrbs=" + lastObservedBalance.Value + "." : ""));
      ValidateMessageLink();
    }

    void ShowDiagnosticAlert(string message) {
      if (InvokeRequired) {
        BeginInvoke(new Action<string>(ShowDiagnosticAlert), message);
        return;
      }
      MessageBox.Show(this, message, "Redemption diagnostic", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void UpdateState(string state, long? balance) {
      if (balance.HasValue) lastObservedBalance = balance;
      if (InvokeRequired) {
        BeginInvoke(new Action<string, long?>(ApplyStateToUi), state, balance);
        return;
      }
      ApplyStateToUi(state, balance);
    }

    void ApplyStateToUi(string state, long? balance) {
      phase.Text = state;
      if (balance.HasValue) orbBalance.Text = "Current Orbs: " + balance.Value.ToString("N0");
      FileLogger.Info("STATE", state + (balance.HasValue ? "; ObservedOrbs=" + balance.Value : ""));
    }

    void Append(string message) {
      FileLogger.Info("RUN", message);
      if (InvokeRequired) {
        BeginInvoke(new Action<string>(AppendToConsole), message);
        return;
      }
      AppendToConsole(message);
    }

    void AppendToConsole(string message) {
      log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
    }

    void DetectClientAndAccount() {
      RefreshClientChoices();
      selected = null;
      if (selectedClientId > 0) {
        try { selected = Process.GetProcessById(selectedClientId); }
        catch { selected = null; }
      }
      if (selected == null) {
        currentIdentityVerified = false;
        int count = ProcessFinder.FindInteractiveClients().Count;
        processStatus.Text = count > 1 ? "Choose a specific running client" : "No supported client window found";
        processStatus.ForeColor = Color.Salmon;
        accountStatus.Text = "Account: unavailable";
        string noSelection = count > 1 ? "Multiple clients found; explicit selection required." : "No supported client window found.";
        if (noSelection != lastDetectionSummary) {
          FileLogger.Info("DETECTION", noSelection);
          lastDetectionSummary = noSelection;
        }
        return;
      }

      string path = ProcessFinder.ImagePath(selected);
      bool visible = ProcessFinder.WindowHandle(selected) != IntPtr.Zero;
      AccountInfo identity = AccountIdentity.Resolve(selected);
      ApplyIdentityResult(selected, path, visible, identity);
    }

    void QueueBackgroundIdentityRefresh() {
      if (selectedClientId <= 0) return;
      if (Interlocked.CompareExchange(ref backgroundDetectionActive, 1, 0) != 0) return;
      int requestedId = selectedClientId;
      ThreadPool.QueueUserWorkItem(delegate {
        Process process = null;
        string path = "";
        bool visible = false;
        AccountInfo identity = new AccountInfo("", "Username: unavailable | Name: unavailable (client process exited)");
        try {
          process = Process.GetProcessById(requestedId);
          if (process.HasExited) process = null;
          if (process != null) {
            path = ProcessFinder.ImagePath(process);
            visible = ProcessFinder.WindowHandle(process) != IntPtr.Zero;
            identity = AccountIdentity.Resolve(process);
          }
        } catch {
          process = null;
        }

        try {
          BeginInvoke(new Action(delegate {
            try {
              if (selectedClientId != requestedId) return;
              if (process == null) {
                if (engine != null) engine.Stop();
                selected = null;
                currentIdentityVerified = false;
                processStatus.Text = "Selected Discord process exited";
                processStatus.ForeColor = Color.Salmon;
                accountStatus.Text = "Account: unavailable";
                FileLogger.Info("DETECTION", "Selected client process exited or became unavailable. Auto-redemption was stopped.");
                return;
              }
              selected = process;
              ApplyIdentityResult(process, path, visible, identity);
            } finally {
              Interlocked.Exchange(ref backgroundDetectionActive, 0);
            }
          }));
        } catch {
          Interlocked.Exchange(ref backgroundDetectionActive, 0);
        }
      });
    }

    void ApplyIdentityResult(Process process, string path, bool visible, AccountInfo identity) {
      currentIdentityVerified = identity.Key.Length > 0;
      processStatus.Text = (visible ? "Ready: " : "Running; no accessibility window: ") + process.ProcessName + " - " + path;
      processStatus.ForeColor = visible ? Color.LightGreen : Color.Gold;
      accountStatus.Text = "Account: " + identity.Display;

      string detectionSummary = "Client=" + ProcessFinder.ClientLabel(process) +
        "; Visible=" + visible + "; AccountVerified=" + currentIdentityVerified + ".";
      if (detectionSummary != lastDetectionSummary) {
        FileLogger.Info("DETECTION", detectionSummary);
        lastDetectionSummary = detectionSummary;
      }

      if (!currentIdentityVerified) return;
      bool changed = identityInitialized && accountKey.Length > 0 && identity.Key != accountKey;
      if (changed) {
        if (engine != null) engine.Stop();
        messageLink.Clear();
        orbBalance.Text = "Current Orbs: Not read yet";
        linkValidation.Text = "Account changed to " + identity.Display + ". Paste this account's DM message link.";
        linkValidation.ForeColor = Color.Salmon;
        messageLink.Focus();
        Append("Account switch detected. The previous account's message link was erased and cannot be reused automatically.");
      }
      accountKey = identity.Key;
      identityInitialized = true;
    }

    void RefreshClientChoices() {
      // Navigation can briefly replace or hide Discord's top-level window. A running
      // automation session is permanently bound to the PID selected at Start.
      if (engine != null) return;
      List<Process> running = ProcessFinder.FindInteractiveClients();
      string snapshot = running.Count == 0 ? "none" : string.Join(" | ", running.Select(process =>
        ProcessFinder.ClientLabel(process) + " PID " + process.Id).ToArray());
      // A menu highlight is never a selection. Keep the currently displayed PID until
      // a ToolStripMenuItem is actually clicked.
      if (snapshot == lastClientSnapshot && clientMenu.Items.Count > 0) return;
      if (clientMenu.Visible) return;
      FileLogger.Info("CLIENTS", "Interactive supported clients: " + snapshot);
      lastClientSnapshot = snapshot;
      clientMenu.Items.Clear();

      if (running.Count == 0) {
        selectedClientId = 0;
        clientSelector.Text = "No client running  ▼";
        var none = new ToolStripMenuItem("No client running") { Enabled = false };
        clientMenu.Items.Add(none);
        return;
      }

      bool selectedStillRunning = IsProcessRunning(selectedClientId);
      if (selectedClientId == 0 && running.Count == 1) selectedClientId = running[0].Id;
      else if (selectedClientId > 0 && !selectedStillRunning) {
        selectedClientId = running.Count == 1 ? running[0].Id : 0;
      }

      foreach (Process process in running) {
        int processId = process.Id;
        string label = ProcessFinder.ClientLabel(process) + " (PID " + processId + ")";
        var item = new ToolStripMenuItem(label) { Checked = processId == selectedClientId };
        item.Click += delegate {
          selectedClientId = processId;
          clientSelector.Text = label + "  ▼";
          lastDetectionSummary = "";
          DetectClientAndAccount();
        };
        clientMenu.Items.Add(item);
      }

      Process selectedProcess = running.FirstOrDefault(process => process.Id == selectedClientId);
      if (selectedProcess == null && IsProcessRunning(selectedClientId)) {
        try { selectedProcess = Process.GetProcessById(selectedClientId); }
        catch { selectedProcess = null; }
      }
      clientSelector.Text = selectedProcess == null
        ? "Select a client...  ▼"
        : ProcessFinder.ClientLabel(selectedProcess) + " (PID " + selectedProcess.Id + ")  ▼";
    }

    static bool IsProcessRunning(int processId) {
      if (processId <= 0) return false;
      try { return !Process.GetProcessById(processId).HasExited; }
      catch { return false; }
    }

    void AddCompactNumber(string text, NumericUpDown input, int x, int y, decimal value) {
      var label = MakeLabel(text, 9, false);
      label.SetBounds(x, y + 2, 275, 27);
      Controls.Add(label);
      input.Minimum = 1;
      input.Maximum = 3600;
      input.Value = value;
      input.TextAlign = HorizontalAlignment.Right;
      input.SetBounds(x + 285, y, 90, 27);
      Controls.Add(input);
    }

    static Label MakeLabel(string text, float size, bool bold) {
      return new Label {
        Text = text,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        AutoSize = false
      };
    }

    static Button MakeButton(string text) {
      return new Button {
        Text = text,
        FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(88, 101, 242),
        ForeColor = Color.White
      };
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr parameter, string text);

    static void SetCue(TextBox textBox, string cue) {
      textBox.HandleCreated += delegate { SendMessage(textBox.Handle, 0x1501, (IntPtr)1, cue); };
    }
  }

  sealed class RedemptionEngine {
    const int Cost = 500;
    readonly Process client;
    readonly IntPtr orbWindow;
    readonly int minDelay;
    readonly int maxDelay;
    readonly bool realRedemption;
    readonly long reserve;
    readonly int maximumClaims;
    readonly string runId = Guid.NewGuid().ToString("N");
    readonly Action<string> log;
    readonly Action<string, long?> state;
    readonly Action<string> alert;
    readonly Action finished;
    readonly Random random = new Random();
    volatile bool stop;
    int processExitLogged;
    Thread worker;
    EventHandler clientExitedHandler;
    CursorPoint lastCursor;
    bool cursorInitialized;
    int completedClaims;

    public RedemptionEngine(Process client, IntPtr orbWindow, int minDelay, int maxDelay,
      bool realRedemption, long reserve, int maximumClaims, Action<string> log,
      Action<string, long?> state, Action<string> alert, Action finished) {
      this.client = client;
      this.orbWindow = orbWindow;
      this.minDelay = minDelay;
      this.maxDelay = maxDelay;
      this.realRedemption = realRedemption;
      this.reserve = Math.Max(0, reserve);
      this.maximumClaims = Math.Max(1, Math.Min(1000, maximumClaims));
      this.log = log;
      this.state = state;
      this.alert = alert;
      this.finished = finished;
    }

    public void Start() {
      stop = false;
      cursorInitialized = GetCursorPos(out lastCursor);
      try {
        client.EnableRaisingEvents = true;
        clientExitedHandler = delegate {
          stop = true;
          if (Interlocked.Exchange(ref processExitLogged, 1) == 0)
            log("Selected Discord process exited. Auto-redemption stopped immediately.");
        };
        client.Exited += clientExitedHandler;
      } catch (Exception ex) {
        log("Process-exit event registration was unavailable; polling remains active: " + ex.Message);
      }
      worker = new Thread(Run) { IsBackground = true };
      worker.SetApartmentState(ApartmentState.STA);
      worker.Start();
    }

    public void Stop() {
      stop = true;
      log("Stop requested.");
    }

    void Run() {
      try {
        log("Run initialized: runId=" + runId + "; mode=" + (realRedemption ? "REAL" : "DRY_RUN") +
          "; client=" + ProcessFinder.ClientLabel(client) + "; reserve=" + reserve +
          "; maximumClaims=" + maximumClaims + "; costPerClaim=" + Cost + ".");
        if (realRedemption)
          RedemptionJournal.WriteRequired(runId, 0, "run_started",
            "REAL mode; client=" + ProcessFinder.ClientLabel(client) + "; reserve=" + reserve +
            "; maximumClaims=" + maximumClaims + "; cost=" + Cost);
        else log("DRY RUN ONLY. The purchase confirmation will never be invoked.");
        if (!PrioritizeClient("Run started") &&
            !PauseForIntervention("Discord could not initially be confirmed visible, focused, and always-on-top")) return;
        int cycle = 0;
        while (!Cancelled()) {
          if (!WaitForAccessibilityWindow()) break;
          cycle++;
          log("Cycle " + cycle + " started.");
          long balance = 0;
          int seconds;
          if (CompletionPresent()) {
            log("Cycle " + cycle + ": an existing Nitro Credit Acquired banner was detected before any new claim.");
            if (!CloseCompletionBanner(cycle, "startup_recovery")) break;
          }
          AutomationElement claim;
          if (ObserveCheckout(out balance, out claim)) {
            log("Cycle " + cycle + ": an already-open checkout was detected. Its proven modal X will be invoked before the card is revalidated.");
            state("Cycle " + cycle + ": existing checkout detected", balance);
            if (!Delay(500) || !DismissCheckoutWithX()) break;
            log("Existing checkout closed. Revalidating the exact SKU card in the currently loaded chat before any Redeem invocation.");
          }

          state("Cycle " + cycle + ": validating loaded redemption message", null);
          AutomationElement redeem = WaitFor("Redeem 500", 20, FindRedeem);
          if (redeem == null) {
            if (!Cancelled()) {
              string warning = "No valid currently loaded 1-Day Nitro Credit / Redeem 500 card was detected. " +
                "Make sure the selected client has an accessibility window, the exact 500-Orb card for SKU " +
                "1298745361602449479 is loaded in the intended DM, and Discord/Phoenix is set to English.";
              log(warning);
              alert(warning);
            }
            break;
          }
          log("Currently loaded message/card validated by exact SKU URL, product title, and Redeem 500 in one accessibility subtree.");
          SafeInvoke(redeem, "Redeem 500");

          state("Cycle " + cycle + ": verifying checkout", null);
          if (!WaitForCheckout(out balance, out claim)) break;
          state(realRedemption ? "Checkout opened; evaluating reserve" : "Checkout opened; no purchase made", balance);

          if (!realRedemption) {
            if (claim == null || !Invokable(claim))
              log("Cycle " + cycle + ": checkout and balance verified, but Claim with Orbs is unavailable. No purchase attempted.");
            else
              log("Cycle " + cycle + ": VERIFIED Claim with Orbs is published, enabled, and invokable. It was NOT clicked.");
            state("Cycle " + cycle + ": dismissing checkout with its X", balance);
            if (!Delay(500) || !DismissCheckoutWithX()) break;
            log("Cycle " + cycle + " complete: checkout closed; no Orbs spent. Observed balance=" + balance + ".");
          } else {
            if (claim == null || !Invokable(claim)) {
              log("REAL cycle stopped safely: exact Claim with Orbs was not invokable. No purchase attempted.");
              DismissCheckoutWithX();
              break;
            }
            if (WouldBreakReserve(balance, reserve)) {
              log("Reserve blocked Claim: balance=" + balance + "; cost=" + Cost + "; reserve=" + reserve + ".");
              RedemptionJournal.WriteRequired(runId, cycle, "reserve_blocked",
                "balance=" + balance + "; cost=" + Cost + "; reserve=" + reserve);
              DismissCheckoutWithX();
              state("Done spending Orbs; " + balance + " Orbs remain", balance);
              break;
            }
            RedemptionJournal.WriteRequired(runId, cycle, "claim_prepared",
              "balance=" + balance + "; projectedBalance=" + (balance - Cost) + "; reserve=" + reserve);
            log("Claim safety delay started. Balance and exact Claim control will be re-read before invocation.");
            if (!Delay(500)) break;
            long recheckedBalance;
            AutomationElement recheckedClaim;
            if (!ObserveCheckout(out recheckedBalance, out recheckedClaim) || recheckedClaim == null || !Invokable(recheckedClaim)) {
              log("Claim revalidation failed. No Claim was invoked.");
              DismissCheckoutWithX();
              break;
            }
            if (WouldBreakReserve(recheckedBalance, reserve)) {
              log("Reserve blocked Claim on second balance read: balance=" + recheckedBalance + "; reserve=" + reserve + ".");
              RedemptionJournal.WriteRequired(runId, cycle, "reserve_blocked_after_recheck",
                "balance=" + recheckedBalance + "; cost=" + Cost + "; reserve=" + reserve);
              DismissCheckoutWithX();
              state("Done spending Orbs; " + recheckedBalance + " Orbs remain", recheckedBalance);
              break;
            }
            balance = recheckedBalance;
            RedemptionJournal.WriteRequired(runId, cycle, "claim_revalidated",
              "balance=" + balance + "; projectedBalance=" + (balance - Cost) + "; target=" + Describe(recheckedClaim));
            RedemptionJournal.WriteRequired(runId, cycle, "claim_invocation_starting",
              "The next operation is the irreversible exact Claim with Orbs InvokePattern call.");
            bool invokeReturned = false;
            try {
              InvokeFreshlyRevalidatedClaim(recheckedClaim);
              invokeReturned = true;
            } catch (Exception invokeError) {
              log("CRITICAL: Claim invocation returned an error; checking for the success banner before any other action: " +
                DescribeException(invokeError));
            }
            JournalAfterClaim(cycle, "claim_invocation_returned",
              "invokeReturned=" + invokeReturned + "; preClaimBalance=" + balance);
            if (!WaitForCompletionAndClose(cycle)) {
              string warning = "Claim was attempted, but the Nitro Credit Acquired banner and its wide Close button could not be safely completed. " +
                "No further claim will be attempted. Leave the banner open and preserve logs.log.";
              log("CRITICAL: " + warning);
              alert(warning);
              break;
            }
            completedClaims++;
            balance -= Cost;
            state("Completed claim " + completedClaims + "; " + balance + " Orbs remain", balance);
            log("Cycle " + cycle + " transaction fully confirmed: success banner detected, wide Close invoked, and banner disappearance verified. " +
              "Tracked balance=" + balance + ".");
            if (completedClaims >= maximumClaims) {
              RedemptionJournal.WriteRequired(runId, cycle, "maximum_claims_reached",
                "completedClaims=" + completedClaims + "; configuredMaximum=" + maximumClaims + "; trackedBalance=" + balance);
              state("Completed configured maximum of " + maximumClaims + " claim(s); " + balance + " Orbs remain", balance);
              log("Configured maximum successful claims reached. No additional Redeem cycle will begin.");
              break;
            }
          }

          seconds = random.Next(minDelay, maxDelay + 1);
          state("Cycle " + cycle + " complete; next " + (realRedemption ? "redemption" : "dry run") + " in " + seconds + "s", balance);
          log("Waiting " + seconds + " seconds before the next " + (realRedemption ? "redemption" : "dry-run") + " cycle.");
          if (!Delay(seconds * 1000)) break;
        }
      } catch (OperationCanceledException) {
        log("Stopped before another control was invoked.");
      } catch (Exception ex) {
        log("ERROR: " + DescribeException(ex));
      } finally {
        IntPtr finalClientWindow = ProcessFinder.WindowHandle(client);
        ReleaseTopmost(finalClientWindow);
        ReleaseTopmost(orbWindow);
        log("Window cleanup: DiscordTopmost=" + IsTopmost(finalClientWindow) +
          "; OrbRedeemerTopmost=" + IsTopmost(orbWindow) +
          "; DiscordMinimized=" + (finalClientWindow != IntPtr.Zero && IsIconic(finalClientWindow)) +
          ". Discord was not re-minimized.");
        try {
          if (clientExitedHandler != null) client.Exited -= clientExitedHandler;
        } catch {}
        finished();
      }
    }

    void InvokeFreshlyRevalidatedClaim(AutomationElement claim) {
      if (Cancelled()) throw new OperationCanceledException();
      log("IRREVERSIBLE invocation preflight: action=Claim with Orbs; target=" + Describe(claim) + ".");
      object pattern;
      if (!claim.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
        throw new InvalidOperationException("The freshly revalidated Claim with Orbs control is no longer invokable.");
      if (Cancelled()) throw new OperationCanceledException();
      ((InvokePattern)pattern).Invoke();
      log("IRREVERSIBLE invocation returned: exact Claim with Orbs control.");
    }

    bool PrioritizeClient(string reason) {
      IntPtr handle = ProcessFinder.WindowHandle(client);
      if (handle == IntPtr.Zero || !IsWindow(handle)) {
        log("Cannot prioritize the selected Discord client because it has no usable window.");
        return false;
      }
      if (IsIconic(handle)) {
        ShowWindowAsync(handle, 9); // SW_RESTORE; never restore the old minimized state.
        for (int attempt = 0; attempt < 20 && IsIconic(handle) && !Cancelled(); attempt++) Thread.Sleep(50);
      }
      bool topmost = SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0,
        SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
      bool directForeground;
      bool attachedRetry;
      string handoffDiagnostic;
      bool foreground = RequestForeground(handle, out directForeground, out attachedRetry, out handoffDiagnostic);
      for (int attempt = 0; attempt < 10 && GetForegroundWindow() != handle && !Cancelled(); attempt++) Thread.Sleep(50);
      bool confirmed = !IsIconic(handle) && IsTopmost(handle) && GetForegroundWindow() == handle;
      log(reason + ": Discord visibility/topmost request=" + topmost +
        "; directForegroundRequest=" + directForeground +
        "; attachedRetryRequest=" + attachedRetry +
        "; foregroundConfirmed=" + foreground +
        "; handoff=[" + handoffDiagnostic + "]" +
        "; fullyConfirmed=" + confirmed + ".");
      if (GetCursorPos(out lastCursor)) cursorInitialized = true;
      return confirmed;
    }

    bool Cancelled() {
      try { return stop || client.HasExited || (GetAsyncKeyState(0x77) & 0x8000) != 0; }
      catch { return true; }
    }

    bool WaitForAccessibilityWindow() {
      bool announced = false;
      while (!Cancelled()) {
        if (ProcessFinder.WindowHandle(client) != IntPtr.Zero) {
          if (announced) log("Discord accessibility window returned. Auto-redemption resumed without changing foreground focus.");
          return true;
        }
        if (!announced) {
          announced = true;
          log("Discord currently exposes no accessibility window. The run is paused and will automatically resume when the same process republishes it.");
          state("Paused: waiting for Discord accessibility window", null);
        }
        Thread.Sleep(500);
      }
      return false;
    }

    bool Delay(int milliseconds) {
      int remaining = milliseconds;
      while (remaining > 0) {
        if (!WaitUntilAllowed()) return false;
        int slice = Math.Min(100, remaining);
        Thread.Sleep(slice);
        remaining -= slice;
      }
      return true;
    }

    bool WaitUntilAllowed() {
      if (Cancelled()) return false;
      CursorPoint current;
      bool gotCursor = GetCursorPos(out current);
      bool moved = gotCursor && cursorInitialized &&
        (current.X != lastCursor.X || current.Y != lastCursor.Y);
      if (gotCursor) {
        lastCursor = current;
        cursorInitialized = true;
      }
      IntPtr handle = ProcessFinder.WindowHandle(client);
      bool minimized = handle != IntPtr.Zero && IsIconic(handle);
      bool lostPriority = handle == IntPtr.Zero || minimized || !IsTopmost(handle) || GetForegroundWindow() != handle;
      if (!moved && !lostPriority) return true;
      string reason = moved
        ? (lostPriority ? "Mouse movement detected and Discord was unfocused/minimized" : "Mouse movement detected")
        : "Discord was unfocused/minimized";
      return PauseForIntervention(reason);
    }

    bool PauseForIntervention(string reason) {
      if (Cancelled()) return false;
      bool orbWasMinimized = orbWindow != IntPtr.Zero && IsIconic(orbWindow);
      while (!Cancelled()) {
        IntPtr clientWindow = ProcessFinder.WindowHandle(client);
        ReleaseTopmost(clientWindow);
        if (orbWindow != IntPtr.Zero && IsWindow(orbWindow)) {
          if (IsIconic(orbWindow)) ShowWindowAsync(orbWindow, 9); // SW_RESTORE
          SetWindowPos(orbWindow, new IntPtr(-1), 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
          bool ignoredDirect;
          bool ignoredAttached;
          string ignoredDiagnostic;
          RequestForeground(orbWindow, out ignoredDirect, out ignoredAttached, out ignoredDiagnostic);
          for (int attempt = 0; attempt < 10 && GetForegroundWindow() != orbWindow && !Cancelled(); attempt++)
            Thread.Sleep(50);
        }
        log("Safety-window activation: OrbRedeemerWasMinimized=" + orbWasMinimized +
          "; OrbRedeemerTopmost=" + IsTopmost(orbWindow) +
          "; OrbRedeemerForeground=" + (GetForegroundWindow() == orbWindow) +
          "; DiscordTopmostAfterRelease=" + IsTopmost(clientWindow) + ".");
        log(reason + ". Everything is paused until the mouse has remained still for five seconds.");
        DateTime stillSince = DateTime.UtcNow;
        int lastShown = -1;
        CursorPoint observed;
        if (GetCursorPos(out observed)) {
          lastCursor = observed;
          cursorInitialized = true;
        }
        while (!Cancelled()) {
          CursorPoint now;
          if (GetCursorPos(out now)) {
            if (!cursorInitialized || now.X != lastCursor.X || now.Y != lastCursor.Y) {
              stillSince = DateTime.UtcNow;
              lastCursor = now;
              cursorInitialized = true;
            }
          }
          double secondsLeftExact = 5.0 - (DateTime.UtcNow - stillSince).TotalSeconds;
          if (secondsLeftExact <= 0) break;
          int secondsLeft = Math.Max(1, (int)Math.Ceiling(secondsLeftExact));
          if (secondsLeft != lastShown) {
            state(reason + " - paused; resuming in " + secondsLeft + "s", null);
            lastShown = secondsLeft;
          }
          Thread.Sleep(100);
        }
        if (Cancelled()) return false;
        if (PrioritizeClient("Five-second mouse-safety pause ended")) {
          // Keep the safety window topmost until Discord has genuinely accepted
          // foreground focus, then release it without activating another window.
          ReleaseTopmost(orbWindow);
          if (orbWasMinimized && orbWindow != IntPtr.Zero && IsWindow(orbWindow))
            ShowWindowAsync(orbWindow, 6); // Restore only the state cached at pause entry.
          state("Resumed: Discord visible, focused, and always-on-top", null);
          log("Mouse remained still for five seconds. Discord was restored to visible, foreground, always-on-top operation.");
          return true;
        }
        reason = "Windows rejected the Discord foreground handoff";
        log("Discord could not regain foreground after the countdown. The run remains paused; the safety window will stay visible and retry after another five motionless seconds.");
      }
      return false;
    }

    bool RequestForeground(IntPtr handle, out bool directRequest, out bool attachedRetry,
      out string diagnostic) {
      directRequest = false;
      attachedRetry = false;
      diagnostic = "not attempted";
      if (handle == IntPtr.Zero || !IsWindow(handle)) {
        diagnostic = "invalid target window";
        return false;
      }
      // When the safety window owns foreground focus, make the transfer from its
      // actual WinForms UI thread. Calling SetForegroundWindow from this engine's
      // worker thread can appear to succeed and then lose foreground as soon as
      // AttachThreadInput is detached.
      if (orbWindow != IntPtr.Zero && IsWindow(orbWindow) && GetForegroundWindow() == orbWindow) {
        try {
          Control safetyWindow = Control.FromHandle(orbWindow);
          if (safetyWindow != null && !safetyWindow.IsDisposed && safetyWindow.IsHandleCreated) {
            bool uiThreadRequest = false;
            safetyWindow.Invoke(new MethodInvoker(delegate {
              BringWindowToTop(handle);
              uiThreadRequest = SetForegroundWindow(handle);
            }));
            directRequest = uiThreadRequest;
            if (GetForegroundWindow() == handle) {
              diagnostic = "safety-window UI-thread request confirmed";
              return true;
            }
          }
        } catch (Exception ex) {
          diagnostic = "safety-window UI-thread request failed: " + ex.GetType().Name;
        }
      }

      directRequest = SetForegroundWindow(handle);
      if (GetForegroundWindow() == handle) {
        diagnostic = "direct request confirmed";
        return true;
      }

      IntPtr foreground = GetForegroundWindow();
      uint foregroundThread = foreground == IntPtr.Zero ? 0 : GetWindowThreadProcessId(foreground, IntPtr.Zero);
      uint targetThread = GetWindowThreadProcessId(handle, IntPtr.Zero);
      uint currentThread = GetCurrentThreadId();
      bool attachedCurrentForeground = false;
      bool attachedCurrentTarget = false;
      bool unlockRequested = false;
      bool allowAnyRequested = false;
      try {
        if (foregroundThread != 0 && currentThread != foregroundThread)
          attachedCurrentForeground = AttachThreadInput(currentThread, foregroundThread, true);
        if (targetThread != 0 && currentThread != targetThread)
          attachedCurrentTarget = AttachThreadInput(currentThread, targetThread, true);
        unlockRequested = LockSetForegroundWindow(2); // LSFW_UNLOCK while this process owns foreground.
        allowAnyRequested = AllowSetForegroundWindow(0xFFFFFFFF); // ASFW_ANY; best-effort.
        BringWindowToTop(handle);
        attachedRetry = SetForegroundWindow(handle);
      } finally {
        if (attachedCurrentTarget) AttachThreadInput(currentThread, targetThread, false);
        if (attachedCurrentForeground) AttachThreadInput(currentThread, foregroundThread, false);
      }
      bool confirmed = GetForegroundWindow() == handle;
      diagnostic = "currentThread=" + currentThread +
        ", foregroundThread=" + foregroundThread +
        ", targetThread=" + targetThread +
        ", attachCurrentForeground=" + attachedCurrentForeground +
        ", attachCurrentTarget=" + attachedCurrentTarget +
        ", unlockForeground=" + unlockRequested +
        ", allowAny=" + allowAnyRequested +
        ", confirmed=" + confirmed;
      return confirmed;
    }

    static bool IsTopmost(IntPtr handle) {
      return handle != IntPtr.Zero && (GetWindowLong(handle, -20) & 0x00000008) != 0;
    }

    static void ReleaseTopmost(IntPtr handle) {
      if (handle != IntPtr.Zero && IsWindow(handle))
        SetWindowPos(handle, new IntPtr(-2), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    AutomationElement WaitFor(string name, int seconds, Func<AutomationElement> find) {
      for (int attempt = 0; attempt < seconds * 2 && !Cancelled();) {
        if (!WaitUntilAllowed()) return null;
        if (ProcessFinder.WindowHandle(client) == IntPtr.Zero) {
          if (!WaitForAccessibilityWindow()) return null;
          continue;
        }
        AutomationElement element = find();
        if (element != null) {
          log("Detected exact " + name + "; waiting 500 ms.");
          if (!Delay(500)) return null;
          AutomationElement rechecked = find();
          if (rechecked != null) return rechecked;
        }
        if (attempt > 0 && attempt % 10 == 0) {
          log("Still waiting for " + name + " after " + (attempt / 2) + " seconds. " + SurfaceSummary());
        }
        if (!Delay(500)) return null;
        attempt++;
      }
      if (!Cancelled()) log("Timed out waiting for " + name + ".");
      return null;
    }

    AutomationElement Root() {
      try {
        IntPtr handle = ProcessFinder.WindowHandle(client);
        if (handle == IntPtr.Zero) {
          log("Accessibility root unavailable: selected PID " + client.Id + " has no usable top-level window handle.");
          return null;
        }
        return AutomationElement.FromHandle(handle);
      } catch (Exception ex) {
        log("Accessibility root lookup failed for PID " + client.Id + ": " + ex.Message);
        return null;
      }
    }

    AutomationElement[] Named(string name) {
      AutomationElement root = Root();
      return Named(root, name);
    }

    AutomationElement[] Named(AutomationElement root, string name) {
      if (root == null) return new AutomationElement[0];
      try {
        return root.FindAll(TreeScope.Descendants,
          new PropertyCondition(AutomationElement.NameProperty, name))
          .Cast<AutomationElement>().ToArray();
      } catch { return new AutomationElement[0]; }
    }

    bool Invokable(AutomationElement element) {
      try {
        object pattern;
        // IsOffscreen is deliberately not a requirement. UI Automation can invoke a
        // published control even when Discord is small and the control is clipped.
        return element != null && element.Current.IsEnabled &&
          element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern);
      } catch { return false; }
    }

    AutomationElement FindRedeem() {
      AutomationElement root = Root();
      if (root == null) return null;
      AutomationElement[] candidates = Named(root, "Redeem 500");
      log("Redeem scan: exact-name candidates=" + candidates.Length + ".");
      foreach (AutomationElement redeem in candidates) {
        if (!Invokable(redeem)) {
          log("Redeem candidate rejected: " + Describe(redeem) + "; reason=disabled or InvokePattern unavailable.");
          continue;
        }
        AutomationElement card = NearestAncestorContaining(redeem, root, elements =>
          elements.Any(element => SafeName(element) == "1-Day Nitro Credit") &&
          elements.Any(element => SafeName(element).Contains(Program.ProductUrl)));
        if (card != null) {
          log("Redeem candidate accepted: " + Describe(redeem) +
            "; proven by shared card ancestor containing exact product title and SKU URL.");
          return redeem;
        }
        log("Redeem candidate rejected: " + Describe(redeem) +
          "; reason=no shared ancestor contained both exact product title and SKU URL.");
      }
      return null;
    }

    bool WaitForCheckout(out long balance, out AutomationElement claim) {
      balance = 0;
      claim = null;
      for (int attempt = 0; attempt < 360 && !Cancelled();) {
        if (!WaitUntilAllowed()) return false;
        if (ProcessFinder.WindowHandle(client) == IntPtr.Zero) {
          if (!WaitForAccessibilityWindow()) return false;
          continue;
        }
        if (ObserveCheckout(out balance, out claim)) return true;
        if (attempt > 0 && attempt % 10 == 0) {
          log("Checkout scan after " + (attempt / 2) + " seconds: " + SurfaceSummary());
        }
        if (!Delay(500)) return false;
        attempt++;
      }
      log("Timed out waiting for checkout balance and Claim with Orbs.");
      return false;
    }

    bool ObserveCheckout(out long balance, out AutomationElement claim) {
      balance = 0;
      AutomationElement[] all = All();
      AutomationElement[] claims = all.Where(element => SafeName(element) == "Claim with Orbs").ToArray();
      claim = claims.FirstOrDefault(Invokable);
      int products = all.Count(element => SafeName(element) == "1-Day Nitro Credit");
      bool hasBalance = TryBalance(all, out balance);
      log("Checkout observation: productTitles=" + products + "; claimCandidates=" + claims.Length +
        "; invokableClaim=" + (claim != null) + "; balanceReadable=" + hasBalance +
        (hasBalance ? "; balance=" + balance : "") + ".");
      if (products == 0) return false;
      return hasBalance && (claim != null || balance < Cost);
    }

    bool TryBalance(AutomationElement[] all, out long value) {
      value = 0;
      foreach (AutomationElement element in all) {
        string name = SafeName(element);
        if (name.IndexOf("Orbs Balance", StringComparison.OrdinalIgnoreCase) < 0) continue;
        Match match = Regex.Match(name, @"Orbs Balance\D*([0-9][0-9,]*)", RegexOptions.IgnoreCase);
        if (match.Success && long.TryParse(match.Groups[1].Value.Replace(",", ""), out value)) return true;
      }

      // Discord exposes the product price (500) and current balance as separate
      // numeric accessibility nodes inside the Checkout window. Resolve them by
      // semantic modal scope, never by visual order or screen position.
      foreach (AutomationElement checkout in all.Where(element =>
        SafeName(element) == "Checkout" && element.Current.ControlType == ControlType.Window)) {
        AutomationElement[] modal = RawDescendants(checkout);
        bool proven = modal.Any(element => SafeName(element) == "1-Day Nitro Credit") &&
          modal.Any(element => SafeName(element) == "Orbs Balance") &&
          modal.Any(element => SafeName(element) == "Claim with Orbs");
        if (!proven) {
          log("Balance modal rejected: Checkout window lacked product, Orbs Balance, or Claim with Orbs evidence.");
          continue;
        }
        long parsed;
        long[] numbers = modal.Select(element => SafeName(element).Replace(",", "").Trim())
          .Where(name => long.TryParse(name, out parsed)).Select(name => long.Parse(name))
          .Distinct().ToArray();
        long[] nonPrice = numbers.Where(number => number != Cost).ToArray();
        log("Balance modal scan: numeric accessibility values=[" +
          string.Join(",", numbers.Select(number => number.ToString()).ToArray()) +
          "]; knownProductPrice=" + Cost + "; nonPriceCandidates=[" +
          string.Join(",", nonPrice.Select(number => number.ToString()).ToArray()) + "].");
        if (nonPrice.Length == 1) {
          value = nonPrice[0];
          log("Balance accepted from proven Checkout modal after excluding exact product price: " + value + ".");
          return true;
        }
        if (numbers.Length == 1 && numbers[0] == Cost) {
          value = Cost;
          log("Balance accepted as 500: proven Checkout modal exposes only one distinct numeric value because price and balance match.");
          return true;
        }
        log("Balance modal rejected: the proven Checkout modal did not expose exactly one unambiguous balance candidate.");
      }

      AutomationElement label = all.FirstOrDefault(element => SafeName(element).Trim() == "Orbs Balance");
      if (label == null) {
        log("Balance scan rejected: no exact Orbs Balance accessibility label exists.");
        return false;
      }
      AutomationElement root = Root();
      int level = 0;
      for (AutomationElement ancestor = RawParent(label); ancestor != null && !SameElement(ancestor, root);
        ancestor = RawParent(ancestor), level++) {
        long parsed;
        long[] numbers = RawDescendants(ancestor)
          .Select(element => SafeName(element).Replace(",", "").Trim())
          .Where(name => long.TryParse(name, out parsed))
          .Select(name => long.Parse(name)).Distinct().ToArray();
        log("Balance ancestry scan: level=" + level + "; ancestor=" + Describe(ancestor) +
          "; numericDescendants=[" + string.Join(",", numbers.Select(number => number.ToString()).ToArray()) + "].");
        if (numbers.Length == 1) {
          value = numbers[0];
          log("Balance accepted from nearest unambiguous accessibility ancestor: " + value + ".");
          return true;
        }
      }
      log("Balance scan rejected: no accessibility ancestor around Orbs Balance contained exactly one numeric value.");
      return false;
    }

    public static bool ReserveAllowsClaim(long currentBalance, long leaveAtLeast) {
      return !WouldBreakReserve(currentBalance, leaveAtLeast);
    }

    static bool WouldBreakReserve(long currentBalance, long leaveAtLeast) {
      return currentBalance < Cost || currentBalance - Cost < Math.Max(0, leaveAtLeast);
    }

    void JournalAfterClaim(int cycle, string stage, string detail) {
      try {
        RedemptionJournal.WriteRequired(runId, cycle, stage, detail);
      } catch (Exception ex) {
        // Once Claim has been invoked, closing the success banner is more important
        // than stopping because the durable transaction entry became unavailable.
        log("CRITICAL JOURNAL FAILURE AFTER CLAIM: stage=" + stage + "; " + DescribeException(ex) +
          ". Continuing only to detect and close the success banner.");
      }
    }

    bool WaitForCompletionAndClose(int cycle) {
      log("Mandatory post-Claim cleanup started. Stop/mouse movement can prevent future claims but will not abandon this Close operation.");
      AutomationElement close = null;
      for (int attempt = 0; attempt < 120 && close == null; attempt++) {
        close = FindCompletionClose();
        if (close == null) {
          if (attempt > 0 && attempt % 8 == 0) PrioritizeClient("Mandatory post-Claim completion cleanup");
          Thread.Sleep(250);
        }
      }
      if (close == null) return false;
      JournalAfterClaim(cycle, "success_detected",
        "Exact Nitro Credit Acquired title and one wide bottom Close button detected; target=" + Describe(close));
      state("Nitro Credit Acquired; closing completion banner", null);
      Thread.Sleep(500);
      close = FindCompletionClose();
      if (close == null || !Invokable(close)) {
        log("Completion Close revalidation failed after the 500 ms delay. No other Close or X will be guessed.");
        return false;
      }
      JournalAfterClaim(cycle, "completion_close_prepared", "Revalidated target=" + Describe(close));
      try {
        InvokeCompletionClose(close);
      } catch (Exception ex) {
        log("Completion Close invocation returned an error; verifying whether the completion banner disappeared: " +
          DescribeException(ex));
      }
      JournalAfterClaim(cycle, "completion_close_invoked", "Wide bottom Close invocation attempted.");
      for (int check = 0; check < 20; check++) {
        if (!CompletionPresent()) {
          JournalAfterClaim(cycle, "completion_confirmed", "Nitro Credit Acquired subtree disappeared.");
          return true;
        }
        Thread.Sleep(200);
      }
      log("The Nitro Credit Acquired banner remained after its exact wide Close was invoked. No X was attempted.");
      return false;
    }

    void InvokeCompletionClose(AutomationElement close) {
      log("Mandatory completion invocation preflight: action=wide bottom Close; target=" + Describe(close) + ".");
      object pattern;
      if (!close.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
        throw new InvalidOperationException("The revalidated wide bottom Close is no longer invokable.");
      ((InvokePattern)pattern).Invoke();
      log("Invoked exact Nitro Credit Acquired wide bottom Close control.");
    }

    bool CloseCompletionBanner(int cycle, string reason) {
      AutomationElement close = FindCompletionClose();
      if (close == null) {
        log("A completion title exists, but exactly one safe wide bottom Close button could not be proven. No X will be used.");
        return false;
      }
      JournalAfterClaim(cycle, reason + "_completion_detected", "target=" + Describe(close));
      if (!Delay(500)) return false;
      close = FindCompletionClose();
      if (close == null) return false;
      try { SafeInvoke(close, "Nitro Credit Acquired wide Close button"); }
      catch (Exception ex) { log("Recovery Close returned an error: " + DescribeException(ex)); }
      JournalAfterClaim(cycle, reason + "_completion_close_invoked", "Wide bottom Close invocation attempted.");
      for (int check = 0; check < 20 && !Cancelled(); check++) {
        if (!CompletionPresent()) return true;
        if (!Delay(200)) return false;
      }
      return false;
    }

    bool CompletionPresent() {
      return All().Any(element => SafeName(element) == "Nitro Credit Acquired");
    }

    AutomationElement FindCompletionClose() {
      AutomationElement root = Root();
      if (root == null) return null;
      AutomationElement[] titles = Named(root, "Nitro Credit Acquired");
      log("Completion scan: exact Nitro Credit Acquired titles=" + titles.Length + ".");
      foreach (AutomationElement title in titles) {
        for (AutomationElement ancestor = Parent(title); ancestor != null && !SameElement(ancestor, root);
          ancestor = Parent(ancestor)) {
          AutomationElement[] descendants = Descendants(ancestor);
          AutomationElement[] candidates = descendants.Where(element => {
            if (SafeName(element) != "Close" || element.Current.ControlType != ControlType.Button || !Invokable(element)) return false;
            string automationId = element.Current.AutomationId ?? "";
            if (automationId == "dialog-close" || automationId == "win-close") return false;
            try {
              var rectangle = element.Current.BoundingRectangle;
              return rectangle.Width >= 100 && rectangle.Height >= 30;
            } catch { return false; }
          }).ToArray();
          if (candidates.Length == 1) {
            log("Completion banner proven. Accepted exactly one wide bottom Close button: " + Describe(candidates[0]) + ".");
            return candidates[0];
          }
        }
      }
      log("Completion Close rejected: no completion-title ancestor contained exactly one invokable wide Close button; no X candidate was accepted.");
      return null;
    }

    bool DismissCheckoutWithX() {
      for (int attempt = 1; attempt <= 3 && !Cancelled(); attempt++) {
        AutomationElement button = WaitFor("checkout X", 20, FindCheckoutX);
        if (button == null) {
          log("Checkout was verified, but its modal X could not be proven from the accessibility tree. Dismiss it manually; no purchase was made.");
          return false;
        }
        SafeInvoke(button, "checkout X");
        for (int check = 0; check < 10 && !Cancelled(); check++) {
          if (!CheckoutPresent()) {
            log("Checkout dismissal confirmed: the proven checkout subtree disappeared after X attempt " + attempt + ".");
            return true;
          }
          if (!Delay(200)) return false;
        }
        log("Checkout X attempt " + attempt + " returned, but checkout is still present. Retrying the newly published scoped X.");
      }
      log("Checkout remained present after three scoped X attempts. The run stopped without claiming anything.");
      return false;
    }

    bool CheckoutPresent() {
      AutomationElement[] all = All();
      return all.Any(element => SafeName(element) == "Checkout") &&
        all.Any(element => SafeName(element) == "Orbs Balance") &&
        all.Any(element => SafeName(element) == "Claim with Orbs");
    }

    AutomationElement FindCheckoutX() {
      AutomationElement root = Root();
      if (root == null) return null;
      AutomationElement[] headings = Named(root, "Checkout");
      log("Checkout-X scan: exact Checkout headings=" + headings.Length + ".");
      foreach (AutomationElement heading in headings) {
        AutomationElement checkout = NearestAncestorContaining(heading, root, elements =>
          elements.Any(element => SafeName(element) == "1-Day Nitro Credit") &&
          elements.Any(element => SafeName(element) == "Claim with Orbs" ||
            SafeName(element).IndexOf("Orbs Balance", StringComparison.OrdinalIgnoreCase) >= 0));
        if (checkout == null) {
          log("Checkout heading rejected: " + Describe(heading) +
            "; reason=no shared modal ancestor with product and Claim/Orbs evidence.");
          continue;
        }
        AutomationElement[] closeButtons = Descendants(checkout)
          .Where(element => SafeName(element) == "Close" && Invokable(element) &&
            element.Current.ControlType == ControlType.Button &&
            element.Current.AutomationId != "win-close").ToArray();
        log("Checkout modal proven. Scoped invokable Button candidates named Close (excluding win-close)=" +
          closeButtons.Length + "; candidates=[" + string.Join(" | ", closeButtons.Select(Describe).ToArray()) + "].");
        if (closeButtons.Length == 1) {
          log("Checkout X accepted by modal scope: " + Describe(closeButtons[0]) + ".");
          return closeButtons[0];
        }
        log("Checkout X rejected: modal scope did not contain exactly one safe Close button.");
      }
      return null;
    }

    AutomationElement NearestAncestorContaining(AutomationElement start, AutomationElement root,
      Func<AutomationElement[], bool> evidence) {
      for (AutomationElement ancestor = Parent(start); ancestor != null && !SameElement(ancestor, root);
        ancestor = Parent(ancestor)) {
        AutomationElement[] elements = Descendants(ancestor);
        if (evidence(elements)) return ancestor;
      }
      return null;
    }

    AutomationElement[] Descendants(AutomationElement element) {
      if (element == null) return new AutomationElement[0];
      try {
        return element.FindAll(TreeScope.Descendants, Condition.TrueCondition)
          .Cast<AutomationElement>().ToArray();
      } catch { return new AutomationElement[0]; }
    }

    AutomationElement[] RawDescendants(AutomationElement element) {
      if (element == null) return new AutomationElement[0];
      try {
        return element.FindAll(TreeScope.Descendants, Automation.RawViewCondition)
          .Cast<AutomationElement>().ToArray();
      } catch { return new AutomationElement[0]; }
    }

    AutomationElement Parent(AutomationElement element) {
      try { return TreeWalker.ControlViewWalker.GetParent(element); }
      catch { return null; }
    }

    AutomationElement RawParent(AutomationElement element) {
      try { return TreeWalker.RawViewWalker.GetParent(element); }
      catch { return null; }
    }

    bool SameElement(AutomationElement first, AutomationElement second) {
      if (first == null || second == null) return false;
      try { return Automation.Compare(first, second); }
      catch { return false; }
    }

    void SafeInvoke(AutomationElement element, string name) {
      if (!WaitUntilAllowed()) throw new OperationCanceledException();
      log("Invocation preflight: action=" + name + "; target=" + Describe(element) + ".");
      object pattern;
      if (!element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) {
        throw new InvalidOperationException(name + " is no longer invokable.");
      }
      if (!WaitUntilAllowed()) throw new OperationCanceledException();
      try {
        ((InvokePattern)pattern).Invoke();
        log("Invoked exact " + name + " control.");
      } catch (Exception ex) {
        log("Accessibility invocation failed during " + name + ": " + DescribeException(ex));
        if (name == "checkout X") {
          Thread.Sleep(150);
          if (!CheckoutPresent()) {
            log("The checkout subtree disappeared during the failed X invocation; treating the confirmed dismissal as successful.");
            return;
          }
        }
        throw;
      }
    }

    AutomationElement[] All() {
      AutomationElement root = Root();
      if (root == null) return new AutomationElement[0];
      try {
        return root.FindAll(TreeScope.Descendants, Condition.TrueCondition)
          .Cast<AutomationElement>().ToArray();
      } catch { return new AutomationElement[0]; }
    }

    string SurfaceSummary() {
      AutomationElement[] all = All();
      int product = all.Count(element => SafeName(element) == "1-Day Nitro Credit");
      int redeem = all.Count(element => SafeName(element) == "Redeem 500");
      int claim = all.Count(element => SafeName(element) == "Claim with Orbs");
      int close = all.Count(element => SafeName(element) == "Close");
      int url = all.Count(element => SafeName(element).Contains(Program.ProductUrl));
      string[] relevant = all.Select(SafeName).Where(name =>
        name.IndexOf("Orb", StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf("Redeem", StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf("Claim", StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf("Nitro", StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf("Checkout", StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.IndexOf(Program.ProductUrl, StringComparison.OrdinalIgnoreCase) >= 0 ||
        name.Equals("Close", StringComparison.OrdinalIgnoreCase))
        .Select(name => name.Length > 140 ? name.Substring(0, 140) + "..." : name)
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(25).ToArray();
      return "Elements=" + all.Length + "; Product=" + product + "; ExactUrl=" + url +
        "; Redeem500=" + redeem + "; ClaimWithOrbs=" + claim + "; Close=" + close +
        "; RelevantNames=[" + string.Join(" | ", relevant) + "].";
    }

    static string SafeName(AutomationElement element) {
      try { return element.Current.Name ?? ""; }
      catch { return ""; }
    }
    static string Describe(AutomationElement element) {
      if (element == null) return "<null>";
      try {
        object invoke;
        return "Name='" + (element.Current.Name ?? "") + "', Type=" +
          element.Current.ControlType.ProgrammaticName + ", AutomationId='" +
          (element.Current.AutomationId ?? "") + "', Enabled=" + element.Current.IsEnabled +
          ", Offscreen=" + element.Current.IsOffscreen + ", InvokePattern=" +
          element.TryGetCurrentPattern(InvokePattern.Pattern, out invoke);
      } catch (Exception ex) { return "<stale accessibility element: " + ex.Message + ">"; }
    }
    static string DescribeException(Exception ex) {
      if (ex == null) return "<null exception>";
      string message = string.IsNullOrWhiteSpace(ex.Message) ? "<empty message>" : ex.Message;
      string inner = ex.InnerException == null ? "none" :
        ex.InnerException.GetType().FullName + ": " +
        (string.IsNullOrWhiteSpace(ex.InnerException.Message) ? "<empty message>" : ex.InnerException.Message);
      string stack = string.IsNullOrWhiteSpace(ex.StackTrace) ? "<no stack trace>" :
        ex.StackTrace.Replace("\r", " ").Replace("\n", " | ");
      return "Type=" + ex.GetType().FullName + "; HResult=0x" + ex.HResult.ToString("X8") +
        "; Message=" + message + "; Inner=" + inner + "; Stack=" + stack;
    }
    static bool SafeOffscreen(AutomationElement element) {
      try { return element.Current.IsOffscreen; }
      catch { return true; }
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr handle);

    [DllImport("user32.dll")]
    static extern bool ShowWindowAsync(IntPtr handle, int command);

    [StructLayout(LayoutKind.Sequential)]
    struct CursorPoint { public int X; public int Y; }

    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOMOVE = 0x0002;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_SHOWWINDOW = 0x0040;

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out CursorPoint point);

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr handle, int index);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr handle, IntPtr processId);

    [DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr handle);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern bool LockSetForegroundWindow(uint lockCode);

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(uint processId);
  }
}
