package com.rushingtech.crosswind;

import android.app.Activity;
import android.content.ContentProvider;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Intent;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.Build;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore;
import android.provider.OpenableColumns;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileNotFoundException;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;

/**
 * Photo mode on Android (Hud.Photo.cs). SHARE copies the photo into the app's cache and hands Android's share sheet a
 * read-only content:// link to that copy (the provider below; the receiving app is granted that one file only), so
 * it works on every supported version and leaves nothing behind in the gallery if the player cancels. SAVE is its own
 * button: it writes the photo into Pictures/Crosswind through MediaStore (Android 10 and later, no permission) and
 * removes the unfinished entry if the write fails.
 */
public final class CrosswindShare {
    static final String AUTHORITY = "com.rushingtech.crosswind.share";

    private CrosswindShare() { }

    /** Opens the share sheet with the picture. False when it couldn't (the caller says so). */
    public static boolean share(final Activity activity, final String path, final String words) {
        try {
            File src = new File(path);
            File dir = new File(activity.getCacheDir(), "share");
            if (!dir.isDirectory() && !dir.mkdirs()) return false;
            File[] old = dir.listFiles();
            if (old != null) for (File f : old) f.delete();      // one shared picture at a time
            File copy = new File(dir, src.getName());
            copy(new FileInputStream(src), new FileOutputStream(copy));
            Uri picture = new Uri.Builder().scheme("content").authority(AUTHORITY).appendPath(copy.getName()).build();
            final Intent send = new Intent(Intent.ACTION_SEND);
            send.setType("image/png");
            send.putExtra(Intent.EXTRA_STREAM, picture);
            send.putExtra(Intent.EXTRA_TEXT, words);
            send.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            activity.runOnUiThread(new Runnable() {
                @Override public void run() {
                    try { activity.startActivity(Intent.createChooser(send, "Share your airport")); } catch (Exception ignored) { }
                }
            });
            return true;
        } catch (Exception e) {
            return false;
        }
    }

    /** Can SAVE put the photo in the gallery here (Android 10 and later). */
    public static boolean canSave() { return Build.VERSION.SDK_INT >= 29; }

    /** Writes the photo into Pictures/Crosswind. False when it couldn't; nothing half-written is left. */
    public static boolean save(Activity activity, String path) {
        if (Build.VERSION.SDK_INT < 29) return false;
        ContentResolver resolver = activity.getContentResolver();
        Uri uri = null;
        try {
            ContentValues row = new ContentValues();
            row.put(MediaStore.Images.Media.DISPLAY_NAME, new File(path).getName());
            row.put(MediaStore.Images.Media.MIME_TYPE, "image/png");
            row.put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/Crosswind");
            row.put(MediaStore.Images.Media.IS_PENDING, 1);
            uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, row);
            if (uri == null) return false;
            OutputStream out = resolver.openOutputStream(uri);
            if (out == null) throw new FileNotFoundException("no stream");
            copy(new FileInputStream(path), out);
            row.clear();
            row.put(MediaStore.Images.Media.IS_PENDING, 0);
            resolver.update(uri, row, null, null);
            return true;
        } catch (Exception e) {
            if (uri != null) try { resolver.delete(uri, null, null); } catch (Exception ignored) { }
            return false;
        }
    }

    static void copy(InputStream in, OutputStream out) throws java.io.IOException {
        try (InputStream i = in; OutputStream o = out) {
            byte[] buffer = new byte[1 << 16];
            for (int n; (n = i.read(buffer)) > 0; ) o.write(buffer, 0, n);
        }
    }

    /** Serves the shared copy, read-only, to the app the player picked (declared in AndroidManifest.xml, not exported). */
    public static final class Provider extends ContentProvider {
        @Override public boolean onCreate() { return true; }

        File fileOf(Uri uri) throws FileNotFoundException {
            String name = uri.getLastPathSegment();
            if (name == null || name.contains("/") || name.contains("..")) throw new FileNotFoundException(String.valueOf(uri));
            File f = new File(new File(getContext().getCacheDir(), "share"), name);
            if (!f.isFile()) throw new FileNotFoundException(String.valueOf(uri));
            return f;
        }

        @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
            if (mode != null && !mode.equals("r")) throw new SecurityException("read only");
            return ParcelFileDescriptor.open(fileOf(uri), ParcelFileDescriptor.MODE_READ_ONLY);
        }

        @Override public String getType(Uri uri) { return "image/png"; }

        @Override public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
            File f;
            try { f = fileOf(uri); } catch (FileNotFoundException e) { return null; }
            MatrixCursor c = new MatrixCursor(new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE });
            c.addRow(new Object[] { f.getName(), f.length() });
            return c;
        }

        @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
        @Override public int delete(Uri uri, String s, String[] a) { throw new UnsupportedOperationException(); }
        @Override public int update(Uri uri, ContentValues v, String s, String[] a) { throw new UnsupportedOperationException(); }
    }
}
