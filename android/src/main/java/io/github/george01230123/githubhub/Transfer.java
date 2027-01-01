package io.github.george01230123.githubhub;

import java.io.*;
import java.security.*;
import java.util.*;
import java.util.regex.*;
import okhttp3.Response;

final class Transfer {
    interface Source { Response open(long offset,String tag) throws Exception; }
    interface Progress { void report(long bytes) throws Exception; }
    static String hash(File f) throws Exception {
        MessageDigest d=MessageDigest.getInstance("SHA-256");
        try(InputStream in=new FileInputStream(f)){
            byte[] buf=new byte[65536]; int n;
            while((n=in.read(buf))!=-1) d.update(buf,0,n);
        }
        StringBuilder s=new StringBuilder();
        for(byte b:d.digest()) s.append(String.format(Locale.ROOT,"%02x",b&255));
        return s.toString();
    }
    static class Invalid extends IOException { Invalid(String reason){super(reason);} }
    static String run(File target,long size,String digest,Source source,Progress progress) throws Exception {
        File part=new File(target+".part"), tagFile=new File(target+".etag");
        if (size<=0) throw new Invalid("发布包大小无效");
        if (target.exists()) return verify(target,size,digest);
        String tag="";
        if(tagFile.isFile()) try(DataInputStream in=new DataInputStream(new FileInputStream(tagFile))){tag=in.readUTF();}
        catch(IOException ignored){tag="";}
        if(part.length()==size && !digest.isEmpty()) return commit(part,target,size,digest);
        long offset=part.length()<size && tag.matches("\"[^\"]+\"") ? part.length() : 0;
        Response initial=source.open(offset,tag);
        if(initial.code()==416 && offset>0){initial.close();offset=0;initial=source.open(0,"");}
        try(Response r=initial){
            String fresh=r.header("ETag","");
            if(r.code()==200) offset=0;
            else if(r.code()==206){
                if(offset<=0 || !tag.equals(fresh) || !("bytes "+offset+"-"+(size-1)+"/"+size).equals(r.header("Content-Range")))
                    throw new Invalid("续传来源发生变化，请移除任务后重新下载");
            } else if(r.code()>=500) throw new IOException("服务器暂不可用 "+r.code());
            else throw new Invalid("下载失败 HTTP "+r.code()+"，请稍后手动重试");
            long len=r.body().contentLength();
            if(len>=0 && len!=size-offset || !"identity".equalsIgnoreCase(r.header("Content-Encoding","identity")))
                throw new Invalid("响应长度或编码不匹配");
            // Deliberately exclude reclaimable caches from the free-space calculation.
            if(target.getParentFile().getUsableSpace()<size-offset) throw new Invalid("空间不足，请释放空间后重试");
            try(RandomAccessFile out=new RandomAccessFile(part,"rw"); InputStream in=r.body().byteStream()){
                if(offset==0){
                    out.setLength(0);
                    try(DataOutputStream t=new DataOutputStream(new FileOutputStream(tagFile))){t.writeUTF(fresh);}
                }
                out.seek(offset);
                byte[] buf=new byte[65536]; int n; long pos=offset,last=0;
                while((n=in.read(buf))!=-1){
                    if(Thread.currentThread().isInterrupted()) throw new InterruptedIOException();
                    if(pos+n>size) throw new Invalid("收到的内容超出发布包大小");
                    out.write(buf,0,n); pos+=n;
                    long now=System.nanoTime();
                    if(now-last>500000000L){progress.report(pos);last=now;}
                }
                out.getFD().sync();
            }
        }
        return commit(part,target,size,digest);
    }
    static String verify(File f,long size,String expected) throws Exception {
        if(f.length()!=size) throw new IOException("下载中断，等待继续");
        String actual=hash(f);
        if(!expected.isEmpty() && !actual.equalsIgnoreCase(expected)) throw new Invalid("SHA-256 不匹配，请移除并重新下载");
        return actual;
    }
    static String commit(File part,File target,long size,String digest) throws Exception {
        String actual=verify(part,size,digest);
        if(!part.renameTo(target)) throw new IOException("无法保存 APK，请检查空间");
        return actual;
    }
}

