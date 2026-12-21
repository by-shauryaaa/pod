namespace AgyPet.Modules.Calendar;

// The in-app steps for creating the user's own Google Cloud project and OAuth client.
// Kept in one place so console links and wording can be updated when Google changes them.
public static class GoogleSetupGuide
{
    public const string HomepageUrl = "https://by-shauryaaa.github.io/pod/";
    public const string PrivacyPolicyUrl = "https://by-shauryaaa.github.io/pod/privacy.html";
    public const string ReportProblemUrl = "https://github.com/by-shauryaaa/pod/issues/new/choose";
    public const string AuthorizedDomain = "by-shauryaaa.github.io";
    public const string CalendarListScopeName = ".../auth/calendar.calendarlist.readonly";
    public const string EventsScopeName = ".../auth/calendar.events.readonly";

    public sealed record Step(string Title, string Body, string? Link, string? LinkLabel);

    public static readonly Step[] Steps =
    {
        new("1. Create a Google Cloud project",
            "Sign in with the Google account whose calendar you want in the pod. Create a new project and give it any name, for example \"agPod\". Make sure it's selected before continuing.",
            "https://console.cloud.google.com/projectcreate", "Open Cloud Console"),
        new("2. Turn on the Google Calendar API",
            "Open the Google Calendar API page for your project and click Enable.",
            "https://console.cloud.google.com/apis/library/calendar-json.googleapis.com", "Open Calendar API"),
        new("3. Set up the consent screen",
            "Open Google Auth Platform and click Get started. App name: \"agPod (personal)\", with your email as support and contact email. " +
            "Audience: External (choose Internal only if the project belongs to a Workspace organisation and every account you'll connect is in it). " +
            "Leave the logo empty. Under Data Access → Add or remove scopes, tick the two calendar scopes below (or \"calendar.readonly\" if they aren't listed), then Save.\n\n" +
            "To avoid signing in again every week, publish the app: under Branding, add the homepage, privacy policy and authorized domain below and save; " +
            "then under Audience click Publish app. Ignore the \"requires verification\" banner — don't submit for review.\n\n" +
            "Quick start instead: stay in Testing and add your account under Audience → Test users. Google then asks you to reconnect every 7 days.",
            "https://console.cloud.google.com/auth/overview", "Open Google Auth Platform"),
        new("4. Create a Desktop app client",
            "Under Clients → Create client, choose Application type \"Desktop app\", name it \"agPod desktop\" and click Create. " +
            "Download the JSON straight away: Google may only show the client secret once. Keep the file private.",
            "https://console.cloud.google.com/auth/clients/create", "Open Clients"),
        new("5. Add the client to agPod",
            "Import the downloaded client_secret_….json file, or paste the client ID and client secret. After importing, you can delete the downloaded file.",
            null, null),
        new("6. Connect your Google account",
            "Click Connect Google account. Google will say it hasn't verified this app — that's expected for your own app: choose Advanced → Go to agPod (unsafe), keep both calendar boxes ticked and continue.",
            null, null)
    };
}
