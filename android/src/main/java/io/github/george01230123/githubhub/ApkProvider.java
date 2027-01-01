package io.github.george01230123.githubhub;

import android.content.*;
import android.database.*;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import java.io.*;

public final class ApkProvider extends ContentProvider {
    @Override public boolean onCreate(){return true;}
    private File resolve(Uri uri){
        String id=uri.getLastPathSegment();
        if(id==null || !id.matches("[0-9]{1,9}")) throw new SecurityException();
        int job=Integer.parseInt(id);
        if(!HubJobs.prefs(getContext()).contains("hash"+job))throw new SecurityException();
        return HubJobs.file(getContext(),job);
    }
    @Override public String getType(Uri uri){return "application/vnd.android.package-archive";}
    @Override public ParcelFileDescriptor openFile(Uri uri,String mode)throws FileNotFoundException{
        if(!mode.equals("r"))throw new SecurityException();
        return ParcelFileDescriptor.open(resolve(uri),ParcelFileDescriptor.MODE_READ_ONLY);
    }
    @Override public Cursor query(Uri uri,String[] projection,String selection,String[] args,String sort){
        File f=resolve(uri);
        MatrixCursor c=new MatrixCursor(new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE});
        c.addRow(new Object[]{f.getName(),f.length()});
        return c;
    }
    @Override public Uri insert(Uri uri,ContentValues v){throw new UnsupportedOperationException();}
    @Override public int update(Uri uri,ContentValues v,String s,String[] args){throw new UnsupportedOperationException();}
    @Override public int delete(Uri uri,String s,String[] args){throw new UnsupportedOperationException();}
}
