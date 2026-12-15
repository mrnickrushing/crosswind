package com.rushingtech.crosswind;

import android.app.Activity;
import android.content.Intent;
import android.util.Base64;
import android.util.Log;

import com.google.android.gms.games.AuthenticationResult;
import com.google.android.gms.games.LeaderboardsClient;
import com.google.android.gms.games.PlayGames;
import com.google.android.gms.games.PlayGamesSdk;
import com.google.android.gms.games.SnapshotsClient;
import com.google.android.gms.games.snapshot.Snapshot;
import com.google.android.gms.games.snapshot.SnapshotMetadataChange;
import com.google.android.gms.tasks.Task;
import com.unity3d.player.UnityPlayer;

/**
 * Google Play Games for Crosswind (Game/Platform/PlayHangar.cs): the Play Games sign-in, one saved game (the "hangar"
 * slot) holding the airport, the leaderboards and the achievements. Nothing returns a value: every answer is a
 * UnitySendMessage to the receiver named in connect(), on Unity's main thread. Slot bytes travel as base64.
 *
 * Each answer starts with the request's tag and a newline: the ticket the caller gave a sign-in, read or post, or the
 * number it gave a write. The caller drops an answer whose tag it is no longer waiting for.
 *
 *   OnPilot("tag\nplayerId\ndisplayName")   signed in
 *   OnNoPilot("tag\nreason")                 not signed in (or the player couldn't be read)
 *   OnSlotRead("tag\nbase64")                the slot as it is now ("" = empty)
 *   OnSlotUnread("tag\nreason")
 *   OnSlotWritten("tag\nbase64")             written; carries what was written
 *   OnSlotMoved("tag\nbase64")               NOT written: the slot isn't what the caller last saw (another device wrote it)
 *   OnSlotUnwritten("tag\nreason")
 *   OnPosted("tag\n1" or "tag\n0")           a score or an achievement was (not) taken
 */
public final class CrosswindPlayGames {
    private static final String LOG = "CrosswindPlayGames";
    private static final int RESOLVE = SnapshotsClient.RESOLUTION_POLICY_MOST_RECENTLY_MODIFIED;
    private static final int SHOW_BOARDS = 0x4357, SHOW_ACHIEVEMENTS = 0x4358;
    private static volatile String receiver = "PlayHangar";
    private static boolean started;

    private CrosswindPlayGames() { }

    private static void answer(String method, String tag, String body) {
        try {
            UnityPlayer.UnitySendMessage(receiver, method, (tag == null ? "" : tag) + "\n" + (body == null ? "" : body));
        } catch (Throwable t) {
            Log.w(LOG, method + " could not be delivered", t);
        }
    }

    private static String reason(Throwable t) {
        if (t == null) return "unknown";
        String m = t.getMessage();
        return m != null && !m.isEmpty() ? m : t.getClass().getSimpleName();
    }

    private interface Job { void run(Activity a) throws Exception; }

    /** Runs on the UI thread with the current activity; if there is none, or the job throws, {@code fail} answers. */
    private static void onUi(final Job job, final String failMethod, final String tag) {
        final Activity a = UnityPlayer.currentActivity;
        if (a == null) { if (failMethod != null) answer(failMethod, tag, "no activity"); return; }
        a.runOnUiThread(() -> {
            try {
                if (!started) { PlayGamesSdk.initialize(a.getApplicationContext()); started = true; }
                job.run(a);
            } catch (Throwable t) {
                if (failMethod != null) answer(failMethod, tag, reason(t));
                else Log.w(LOG, "request failed", t);
            }
        });
    }

    private static boolean signedIn(Task<AuthenticationResult> task) {
        return task.isSuccessful() && task.getResult() != null && task.getResult().isAuthenticated();
    }

    /** Starts Play Games (which signs a returning player in by itself) and says who, if anyone, is signed in. */
    public static void connect(String unityReceiver, final String tag) {
        if (unityReceiver != null && !unityReceiver.isEmpty()) receiver = unityReceiver;
        onUi(a -> PlayGames.getGamesSignInClient(a).isAuthenticated().addOnCompleteListener(task -> {
            if (signedIn(task)) whoIsFlying(a, tag);
            else answer("OnNoPilot", tag, task.isSuccessful() ? "" : reason(task.getException()));
        }), "OnNoPilot", tag);
    }

    /** Play Games' own sign-in, for the SIGN IN row in Settings. */
    public static void signIn(final String tag) {
        onUi(a -> PlayGames.getGamesSignInClient(a).signIn().addOnCompleteListener(task -> {
            if (signedIn(task)) whoIsFlying(a, tag);
            else answer("OnNoPilot", tag, task.isSuccessful() ? "cancelled" : reason(task.getException()));
        }), "OnNoPilot", tag);
    }

    private static void whoIsFlying(Activity a, final String tag) {
        try {
            PlayGames.getPlayersClient(a).getCurrentPlayer().addOnCompleteListener(task -> {
                if (task.isSuccessful() && task.getResult() != null && task.getResult().getPlayerId() != null)
                    answer("OnPilot", tag, task.getResult().getPlayerId() + "\n" + clean(task.getResult().getDisplayName()));
                else answer("OnNoPilot", tag, "player unknown");
            });
        } catch (Throwable t) {
            answer("OnNoPilot", tag, reason(t));
        }
    }

    private static String clean(String name) { return name == null ? "" : name.replace('\n', ' '); }

    /** Reads the slot, making an empty one the first time. */
    public static void read(final String slot, final String tag) {
        onUi(a -> {
            final SnapshotsClient snapshots = PlayGames.getSnapshotsClient(a);
            snapshots.open(slot, true, RESOLVE).addOnCompleteListener(task -> {
                try {
                    Snapshot s = opened(task);
                    if (s == null) { answer("OnSlotUnread", tag, task.isSuccessful() ? "conflict" : reason(task.getException())); return; }
                    byte[] bytes = s.getSnapshotContents().readFully();
                    snapshots.discardAndClose(s);
                    answer("OnSlotRead", tag, base64(bytes));
                } catch (Throwable t) {
                    answer("OnSlotUnread", tag, reason(t));
                }
            });
        }, "OnSlotUnread", tag);
    }

    /**
     * Writes {@code data} (base64) into the slot, but only if the slot still holds {@code seen} (base64, what the caller
     * last read or wrote); otherwise nothing is written and OnSlotMoved carries what is there. {@code overrule} writes
     * whatever is there. {@code id} is the write's own number, echoed in the answer.
     */
    public static void write(final String slot, final String data, final String seen, final boolean overrule, final String label, final int id) {
        final String tag = Integer.toString(id);
        onUi(a -> {
            final SnapshotsClient snapshots = PlayGames.getSnapshotsClient(a);
            snapshots.open(slot, true, RESOLVE).addOnCompleteListener(task -> {
                try {
                    Snapshot s = opened(task);
                    if (s == null) { answer("OnSlotUnwritten", tag, task.isSuccessful() ? "conflict" : reason(task.getException())); return; }
                    String there = base64(s.getSnapshotContents().readFully());
                    if (!overrule && !there.equals(seen == null ? "" : seen)) {
                        snapshots.discardAndClose(s);
                        answer("OnSlotMoved", tag, there);
                        return;
                    }
                    byte[] bytes = data == null || data.isEmpty() ? new byte[0] : Base64.decode(data, Base64.NO_WRAP);
                    if (!s.getSnapshotContents().writeBytes(bytes)) {
                        snapshots.discardAndClose(s);
                        answer("OnSlotUnwritten", tag, "not accepted");
                        return;
                    }
                    SnapshotMetadataChange meta = new SnapshotMetadataChange.Builder().setDescription(label == null ? "" : label).build();
                    snapshots.commitAndClose(s, meta).addOnCompleteListener(done -> {
                        if (done.isSuccessful()) answer("OnSlotWritten", tag, data == null ? "" : data);
                        else answer("OnSlotUnwritten", tag, reason(done.getException()));
                    });
                } catch (Throwable t) {
                    answer("OnSlotUnwritten", tag, reason(t));
                }
            });
        }, "OnSlotUnwritten", tag);
    }

    private static Snapshot opened(Task<SnapshotsClient.DataOrConflict<Snapshot>> task) {
        if (!task.isSuccessful() || task.getResult() == null || task.getResult().isConflict()) return null;
        return task.getResult().getData();
    }

    private static String base64(byte[] b) {
        return b == null || b.length == 0 ? "" : Base64.encodeToString(b, Base64.NO_WRAP);
    }

    /** Posts a score to one leaderboard (Play keeps the best, and the day's and the week's). */
    public static void postScore(final String board, final long value, final String tag) {
        onUi(a -> PlayGames.getLeaderboardsClient(a).submitScoreImmediate(board, value)
            .addOnCompleteListener(task -> answer("OnPosted", tag, task.isSuccessful() ? "1" : "0")), "OnPosted", tag);
    }

    /** Unlocks one achievement (unlocking it again does nothing). */
    public static void unlock(final String achievement, final String tag) {
        onUi(a -> PlayGames.getAchievementsClient(a).unlockImmediate(achievement)
            .addOnCompleteListener(task -> answer("OnPosted", tag, task.isSuccessful() ? "1" : "0")), "OnPosted", tag);
    }

    /** Play Games' own screen with every leaderboard. */
    public static void showBoards() {
        onUi(a -> {
            LeaderboardsClient boards = PlayGames.getLeaderboardsClient(a);
            boards.getAllLeaderboardsIntent()
                .addOnSuccessListener(i -> launch(a, i, SHOW_BOARDS))
                .addOnFailureListener(t -> Log.w(LOG, "leaderboards not shown", t));
        }, null, null);
    }

    /** Play Games' own achievements screen. */
    public static void showAchievements() {
        onUi(a -> PlayGames.getAchievementsClient(a).getAchievementsIntent()
            .addOnSuccessListener(i -> launch(a, i, SHOW_ACHIEVEMENTS))
            .addOnFailureListener(t -> Log.w(LOG, "achievements not shown", t)), null, null);
    }

    private static void launch(Activity a, Intent i, int code) {
        try { a.startActivityForResult(i, code); } catch (Throwable t) { Log.w(LOG, "screen not opened", t); }
    }
}
