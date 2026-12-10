package com.rushingtech.crosswind;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.provider.MediaStore;

import java.io.File;
import java.io.FileInputStream;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * Photo mode's SHARE on Android (Hud.Photo.cs). The game's photos live in its private folder, which other apps
 * cannot read, so on Android 10 and later the picture is first copied into the shared gallery (Pictures/Crosswind,
 * through MediaStore: no storage permission needed) and that copy goes to Android's share sheet. Older versions
 * share the words only.
 */
public final class CrosswindShare {
    private CrosswindShare() { }

    /** Opens the share sheet. True when the picture went with it (and is now in the gallery). */
    public static boolean share(final Activity activity, final String path, final String words) {
        try {
            Uri picture = Build.VERSION.SDK_INT >= 29 ? toGallery(activity, path) : null;
            final Intent send = new Intent(Intent.ACTION_SEND);
            send.putExtra(Intent.EXTRA_TEXT, words);
            if (picture != null) {
                send.setType("image/png");
                send.putExtra(Intent.EXTRA_STREAM, picture);
                send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            } else {
                send.setType("text/plain");
            }
            activity.runOnUiThread(new Runnable() {
                @Override public void run() { activity.startActivity(Intent.createChooser(send, "Share your airport")); }
            });
            return picture != null;
        } catch (Exception e) {
            return false;
        }
    }

    private static Uri toGallery(Activity activity, String path) throws Exception {
        ContentResolver resolver = activity.getContentResolver();
        ContentValues row = new ContentValues();
        row.put(MediaStore.Images.Media.DISPLAY_NAME, new File(path).getName());
        row.put(MediaStore.Images.Media.MIME_TYPE, "image/png");
        row.put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/Crosswind");
        row.put(MediaStore.Images.Media.IS_PENDING, 1);
        Uri uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, row);
        if (uri == null) return null;
        try (InputStream in = new FileInputStream(path); OutputStream out = resolver.openOutputStream(uri)) {
            byte[] buffer = new byte[1 << 16];
            for (int n; (n = in.read(buffer)) > 0; ) out.write(buffer, 0, n);
        }
        row.clear();
        row.put(MediaStore.Images.Media.IS_PENDING, 0);
        resolver.update(uri, row, null, null);
        return uri;
    }
}
