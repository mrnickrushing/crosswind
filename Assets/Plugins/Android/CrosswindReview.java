package com.rushingtech.crosswind;

import android.app.Activity;

import com.google.android.play.core.review.ReviewInfo;
import com.google.android.play.core.review.ReviewManager;
import com.google.android.play.core.review.ReviewManagerFactory;

/**
 * Google Play's in-app review card, asked for once after a new star (Hud.Rate.cs). Play decides whether the card is
 * shown and never says whether the player rated, so the game carries on the same either way; any failure is quiet.
 */
public final class CrosswindReview {
    private CrosswindReview() {}

    public static void ask(final Activity activity) {
        activity.runOnUiThread(() -> {
            try {
                ReviewManager manager = ReviewManagerFactory.create(activity);
                manager.requestReviewFlow().addOnCompleteListener(request -> {
                    if (!request.isSuccessful() || activity.isFinishing()) return;
                    ReviewInfo info = request.getResult();
                    manager.launchReviewFlow(activity, info);
                });
            } catch (Throwable ignored) {
            }
        });
    }
}
