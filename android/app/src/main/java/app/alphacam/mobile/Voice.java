package app.alphacam.mobile;

import android.media.*;
import android.os.Process;
import java.nio.*;
import java.util.function.Consumer;

/** The phone alone decides whether to open a microphone. No local recording. */
final class Voice extends Thread {
    static {System.loadLibrary("alphavoice");}
    private static native long open();
    private static native int encode(long ptr,float[] pcm,byte[] packet);
    private static native void close(long ptr);
    private final Consumer<byte[]> send;
    private final Consumer<String> error;
    final VoiceGain meter=new VoiceGain();
    private final java.util.concurrent.ArrayBlockingQueue<byte[]> pool=new java.util.concurrent.ArrayBlockingQueue<>(8);
    void recycle(byte[] packet){if(packet!=null)pool.offer(packet);}
    volatile String source="Starting microphone";
    volatile boolean stopped;
    private final AudioManager manager;
    private AudioRecord active;
    void shutdown(){
        synchronized(this){
            stopped=true;
            if(active!=null)try{active.stop();}catch(IllegalStateException ignored){}
        }
    }
    Voice(AudioManager manager,Consumer<byte[]> send,Consumer<String> error){
        super("AlphaCam microphone");this.manager=manager;this.send=send;this.error=error;
    }
    private AudioRecord choose(){
        for(int inputSource:new int[]{MediaRecorder.AudioSource.UNPROCESSED,MediaRecorder.AudioSource.MIC}){
        for(int channels:new int[]{AudioFormat.CHANNEL_IN_STEREO,AudioFormat.CHANNEL_IN_MONO}){
        for(int encoding:android.os.Build.VERSION.SDK_INT>=31?
            new int[]{AudioFormat.ENCODING_PCM_24BIT_PACKED,AudioFormat.ENCODING_PCM_FLOAT,AudioFormat.ENCODING_PCM_16BIT}:
            new int[]{AudioFormat.ENCODING_PCM_FLOAT,AudioFormat.ENCODING_PCM_16BIT}){
            if(stopped)throw new IllegalStateException();
            AudioRecord rec=null;
            try{
                AudioFormat format=new AudioFormat.Builder().setEncoding(encoding).setSampleRate(48000).setChannelMask(channels).build();
                rec=new AudioRecord.Builder().setAudioSource(inputSource)
                    .setAudioFormat(format).setBufferSizeInBytes(38400).build();
                for(AudioDeviceInfo input:manager.getDevices(AudioManager.GET_DEVICES_INPUTS))
                    if(input.getType()==AudioDeviceInfo.TYPE_BUILTIN_MIC){rec.setPreferredDevice(input);break;}
                synchronized(this){
                    if(stopped)throw new IllegalStateException();
                    rec.startRecording();active=rec;
                }
                if(rec.getRecordingState()==AudioRecord.RECORDSTATE_RECORDING && rec.getSampleRate()==48000)return rec;
            }catch(SecurityException denied){
                if(rec!=null)rec.release();
                throw denied;
            }catch(IllegalArgumentException|UnsupportedOperationException|IllegalStateException ignored){}
            synchronized(this){active=null;if(rec!=null)rec.release();}
        }
        }
        }
        throw new IllegalStateException("No working input");
    }
    public void run(){
        long encoder=0; AudioRecord rec=null;
        try{
            Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO);
            if(stopped)return;
            encoder=open();if(encoder==0)throw new IllegalStateException();
            rec=choose();
            int channels=rec.getChannelCount(),format=rec.getAudioFormat();
            int bytes=format==AudioFormat.ENCODING_PCM_24BIT_PACKED?3:format==AudioFormat.ENCODING_PCM_FLOAT?4:2;
            int count=960*channels*bytes;
            ByteBuffer raw=ByteBuffer.allocateDirect(count).order(ByteOrder.LITTLE_ENDIAN);
            float[] pcm=new float[960];
            source=(bytes==3?"24 bit":bytes==4?"Float":"16 bit")+"  /  "+(channels==2?"Stereo to mono":"Mono");
            for(int i=0;i<8;i++)pool.offer(new byte[800]);
            int pos=0;
            while(!stopped){
                raw.clear();
                int n=rec.read(raw,(960-pos)*channels*bytes,AudioRecord.READ_BLOCKING);
                if(n<=0 || n%(channels*bytes)!=0)throw new IllegalStateException();
                raw.position(0);
                while(raw.position()<n){
                    float value=0;
                    for(int c=0;c<channels;c++){
                        if(bytes==3)value+=((raw.get()&255)|((raw.get()&255)<<8)|(raw.get()<<16))/8388608f;
                        else if(bytes==4)value+=raw.getFloat();
                        else value+=raw.getShort()/32768f;
                    }
                    pcm[pos++]=Math.max(-1f,Math.min(1f,value/channels));
                }
                if(pos==960){
                    meter.process(pcm,Capture.boost);
                    byte[] packet=pool.poll();
                    if(packet==null){pos=0;continue;}
                    if(encode(encoder,pcm,packet)!=800)throw new IllegalStateException();
                    if(!stopped)send.accept(packet);
                    pos=0;
                }
            }
        }catch(Exception|LinkageError e){if(!stopped)error.accept("Mic unavailable. Check permission or select video only.");}
        finally{
            synchronized(this){active=null;}
            if(rec!=null){try{rec.stop();}catch(Exception ignored){}rec.release();}
            if(encoder!=0)close(encoder);
        }
    }
}