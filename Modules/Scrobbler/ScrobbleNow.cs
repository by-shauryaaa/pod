namespace AgyPet.Modules.Scrobbler;

public enum ScrobbleStage { Counting, Sent, Offline, Skipped, SignIn }

// How the song on the Music card is doing. Part: how much of what Last.fm asks for has been heard; Left: how much longer it takes.
// Settled: it was sent more than four seconds ago, so there's no need to say it any more.
public sealed record ScrobbleNow(ScrobbleStage Stage, double Part = 0, TimeSpan Left = default, bool Settled = false);
