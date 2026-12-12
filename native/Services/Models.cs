using System.Collections.Generic;

namespace XiaoErduo
{
    // Data contracts use the same names as the JSON, Markdown metadata and model protocol.
    internal sealed class CompanionTask
    {
        public string id { get; set; }
        public string title { get; set; }
        public bool done { get; set; }
        public string createdAt { get; set; }
        public string completedAt { get; set; }
    }
    internal sealed class CompanionNote
    {
        public string id { get; set; }
        public string text { get; set; }
        public string createdAt { get; set; }
    }
    internal sealed class CompanionSnapshot
    {
        public string date { get; set; }
        public List<CompanionTask> tasks { get; set; } = new List<CompanionTask>();
        public List<CompanionNote> notes { get; set; } = new List<CompanionNote>();
        public List<CompanionNote> memories { get; set; } = new List<CompanionNote>();
        public bool contextEnabled { get; set; }
        public string storagePath { get; set; }
        public string revision { get; set; }
    }
    internal class CompanionMutation
    {
        public string type { get; set; }
        public string title { get; set; }
        public string text { get; set; }
        public string id { get; set; }
        public bool done { get; set; }
        public bool enabled { get; set; }
    }
    internal sealed class CompanionSuggestion : CompanionMutation { }
    internal sealed class WorkPeriod
    {
        public string start { get; set; }
        public string end { get; set; }
    }
    internal sealed class RoutinePreferences
    {
        public bool enabled { get; set; } = true;
        public List<int> workdays { get; set; } = new List<int> { 1, 2, 3, 4, 5 };
        public List<WorkPeriod> periods { get; set; } = new List<WorkPeriod> {
            new WorkPeriod { start = "09:00", end = "12:00" }, new WorkPeriod { start = "13:30", end = "18:00" }
        };
        public bool bootGreeting { get; set; } = true;
        public bool returnGreeting { get; set; } = true;
        public int returnAfterMinutes { get; set; } = 3;
    }
    internal sealed class BreakPreferences
    {
        public bool enabled { get; set; }
        public int afterMinutes { get; set; } = 50;
        public int resetAfterMinutes { get; set; } = 3;
    }
    internal sealed class DesktopPreferences
    {
        public bool launchAtLogin { get; set; }
        public bool alwaysOnTop { get; set; } = true;
        public string interactionFrequency { get; set; } = "normal";
        public bool quietNow { get; set; }
        public bool quietEnabled { get; set; }
        public string quietStart { get; set; } = "22:00";
        public string quietEnd { get; set; } = "08:00";
        public bool quietFullscreen { get; set; } = true;
        public RoutinePreferences routine { get; set; } = new RoutinePreferences();
        public BreakPreferences breakReminder { get; set; } = new BreakPreferences();
    }
    internal sealed class PreferencesSnapshot
    {
        public DesktopPreferences value { get; set; } = new DesktopPreferences();
        public string revision { get; set; }
    }
    internal sealed class TaskReference
    {
        public string date { get; set; }
        public string id { get; set; }
    }
    internal sealed class FocusSession
    {
        public string id { get; set; }
        public string label { get; set; }
        public long durationMs { get; set; }
        public long remainingMs { get; set; }
        public long? deadline { get; set; }
        public string status { get; set; }
        public long startedAt { get; set; }
        public long? completedAt { get; set; }
    }
    internal sealed class TaskReminder
    {
        public string id { get; set; }
        public TaskReference task { get; set; }
        public string title { get; set; }
        public long dueAt { get; set; }
        public long createdAt { get; set; }
        public string status { get; set; }
    }
    internal sealed class DesktopNotice
    {
        public string id { get; set; }
        public string kind { get; set; }
        public string title { get; set; }
        public long createdAt { get; set; }
        public long? deliveredAt { get; set; }
        public string status { get; set; }
        public string reminderId { get; set; }
    }
    internal sealed class ProductivitySnapshot
    {
        public string revision { get; set; }
        public FocusSession focus { get; set; }
        public List<TaskReminder> reminders { get; set; } = new List<TaskReminder>();
        public List<DesktopNotice> notices { get; set; } = new List<DesktopNotice>();
    }
    internal sealed class ProductivityCommand
    {
        public string type { get; set; }
        public string label { get; set; }
        public int minutes { get; set; }
        public string id { get; set; }
        public TaskReference task { get; set; }
        public long dueAt { get; set; }
    }
    internal sealed class QuietStatus
    {
        public bool active { get; set; }
        public string reason { get; set; }
    }
    internal sealed class StartupStatus
    {
        public bool supported { get; set; }
        public bool enabled { get; set; }
        public string error { get; set; }
    }
    internal class BreakReminder
    {
        public string id { get; set; }
        public long createdAt { get; set; }
        public long expiresAt { get; set; }
        public string message { get; set; }
    }
    internal sealed class RoutineGreeting : BreakReminder
    {
        public string kind { get; set; }
    }
    internal sealed class RoutineSnapshot
    {
        public string phase { get; set; } = "disabled";
        public RoutineGreeting greeting { get; set; }
        public string error { get; set; }
    }
    internal sealed class BreakSnapshot
    {
        public BreakReminder reminder { get; set; }
        public string error { get; set; }
    }
    internal sealed class PetBehaviorReport
    {
        public string mode { get; set; }
        public string scene { get; set; }
        public string pendingScene { get; set; }
        public string reason { get; set; }
        public string activity { get; set; }
        public bool ready { get; set; }
        public string action { get; set; }
        public string actionSource { get; set; }
    }
    internal sealed class BehaviorSnapshot
    {
        public PetBehaviorReport pet { get; set; }
        public string visibility { get; set; } = "visible";
    }
    internal sealed class DesktopSnapshot
    {
        public BehaviorSnapshot behavior { get; set; } = new BehaviorSnapshot();
        public RoutineSnapshot routine { get; set; } = new RoutineSnapshot();
        public BreakSnapshot breakReminder { get; set; } = new BreakSnapshot();
        public string runtimeError { get; set; }
        public PreferencesSnapshot preferences { get; set; } = new PreferencesSnapshot();
        public ProductivitySnapshot productivity { get; set; } = new ProductivitySnapshot();
        public QuietStatus quiet { get; set; } = new QuietStatus();
        public StartupStatus startup { get; set; } = new StartupStatus();
        public string fullscreenDetection { get; set; } = "checking";
    }
}
