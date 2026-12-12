package com.rushingtech.crosswind;

import android.app.Activity;
import android.os.CancellationSignal;

import androidx.core.content.ContextCompat;
import androidx.credentials.ClearCredentialStateRequest;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.ClearCredentialException;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.NoCredentialException;

import com.google.android.libraries.identity.googleid.GetGoogleIdOption;
import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import com.unity3d.player.UnityPlayer;

/**
 * Sign in with Google for the Crosswind account (Game/Platform/GoogleAccount.cs), through Android's Credential
 * Manager. The game asks for one thing: an ID token for the player's Google account, issued for the game's OAuth web
 * client id, which the friends server checks with Google. Nothing else is requested (no email or profile scope is
 * used by the game) and the token is never stored here.
 *
 * Answers go back to the Unity object named in the call: OnGoogleToken(idToken), or OnGoogleFailed(reason) where the
 * reason is "cancelled", "none" (a quiet request found no account already signed in to the game) or a short message.
 */
public final class CrosswindGoogle {
    private CrosswindGoogle() { }

    /**
     * quiet: only an account that has signed in to the game before, chosen without a sheet when there is exactly one
     * (used to refresh the token). Otherwise Google's own "Sign in with Google" sheet.
     */
    public static void signIn(final Activity activity, final String webClientId, final String receiver, final boolean quiet) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    GetCredentialRequest.Builder request = new GetCredentialRequest.Builder();
                    if (quiet)
                        request.addCredentialOption(new GetGoogleIdOption.Builder()
                            .setServerClientId(webClientId).setFilterByAuthorizedAccounts(true).setAutoSelectEnabled(true).build());
                    else
                        request.addCredentialOption(new GetSignInWithGoogleOption.Builder(webClientId).build());
                    CredentialManager.create(activity).getCredentialAsync(activity, request.build(), new CancellationSignal(),
                        ContextCompat.getMainExecutor(activity), new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                            @Override public void onResult(GetCredentialResponse response) {
                                Credential credential = response.getCredential();
                                if (credential instanceof CustomCredential
                                        && GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(credential.getType())) {
                                    try {
                                        tell(receiver, "OnGoogleToken", GoogleIdTokenCredential.createFrom(credential.getData()).getIdToken());
                                        return;
                                    } catch (Exception e) { /* falls through to the failure below */ }
                                }
                                tell(receiver, "OnGoogleFailed", "Google sent something unexpected");
                            }

                            @Override public void onError(GetCredentialException e) {
                                tell(receiver, "OnGoogleFailed", e instanceof GetCredentialCancellationException ? "cancelled"
                                    : e instanceof NoCredentialException ? "none" : "Sign in with Google failed");
                            }
                        });
                } catch (Throwable t) {
                    tell(receiver, "OnGoogleFailed", "Sign in with Google isn't available on this device");
                }
            }
        });
    }

    /** Signing out: Credential Manager forgets which account the game was using, so the next sign-in asks again. */
    public static void signOut(final Activity activity) {
        activity.runOnUiThread(new Runnable() {
            @Override public void run() {
                try {
                    CredentialManager.create(activity).clearCredentialStateAsync(new ClearCredentialStateRequest(), new CancellationSignal(),
                        ContextCompat.getMainExecutor(activity), new CredentialManagerCallback<Void, ClearCredentialException>() {
                            @Override public void onResult(Void nothing) { }
                            @Override public void onError(ClearCredentialException e) { }
                        });
                } catch (Throwable t) { /* nothing to forget */ }
            }
        });
    }

    private static void tell(String receiver, String method, String value) {
        UnityPlayer.UnitySendMessage(receiver, method, value == null ? "" : value);
    }
}
