package app.alphacam.mobile;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.pm.*;
import android.graphics.SurfaceTexture;
import android.hardware.camera2.*;
import android.media.*;
import android.os.*;
import android.util.*;
import android.view.Surface;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.*;
import java.util.*;
import java.util.concurrent.*;
import javax.net.ssl.SSLSocket;

public class Capture extends Service {
    static volatile Link current;
    static volatile String status="Scan the QR shown on your PC";
    static volatile Pairing peer;
    static volatile SurfaceTexture texture;
    static volatile boolean front,portrait;
    static volatile boolean paused,visible;
    private android.net.wifi.WifiManager.WifiLock radio;
    private android.net.wifi.WifiManager.MulticastLock multicast;
    private int retries;

    private void keepWifiResponsive(){
        if(radio!=null || Build.VERSION.SDK_INT<29)return;
        try{
            android.net.wifi.WifiManager manager=getApplicationContext().getSystemService(android.net.wifi.WifiManager.class);
            radio=manager.createWifiLock(android.net.wifi.WifiManager.WIFI_MODE_FULL_LOW_LATENCY,"AlphaCam:stream");
            radio.acquire();
        }catch(RuntimeException unavailable){radio=null;}
    }
    private void acquireMulticast(){
        if(multicast!=null)return;
        try{
            android.net.wifi.WifiManager manager=getApplicationContext().getSystemService(android.net.wifi.WifiManager.class);
            if(manager==null)return;
            android.net.wifi.WifiManager.MulticastLock lock=manager.createMulticastLock("AlphaCam:discover");
            lock.setReferenceCounted(false);
            lock.acquire();
            multicast=lock;
        }catch(RuntimeException unavailable){multicast=null;}
    }
    private void releaseMulticast(){
        if(multicast!=null){
            try{if(multicast.isHeld())multicast.release();}catch(RuntimeException ignored){}
            multicast=null;
        }
    }
    private void releaseWifi(){
        releaseMulticast();
        if(radio!=null){
            try{if(radio.isHeld())radio.release();}catch(RuntimeException ignored){}
            radio=null;
        }
    }
    static volatile boolean boost=true;
    static final StreamChoice choice=new StreamChoice();
    static volatile int previewWidth=640,previewHeight=360;
    static final String STOP="app.alphacam.STOP";
    public IBinder onBind(Intent i){return null;}
    public int onStartCommand(Intent intent,int flags,int start){
        if(intent==null || STOP.equals(intent.getAction()) || peer==null){
            end(false,"Stopped");return START_NOT_STICKY;
        }
        if(current!=null)return START_NOT_STICKY;
        int mode=choice.consume(intent.getLongExtra("startTicket",0),
            checkSelfPermission(Manifest.permission.RECORD_AUDIO)==PackageManager.PERMISSION_GRANTED);
        if(mode<0){stopSelf(start);return START_NOT_STICKY;}
        NotificationManager nm=getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("live","Active camera",NotificationManager.IMPORTANCE_LOW));
        PendingIntent stop=PendingIntent.getService(this,0,new Intent(this,Capture.class).setAction(STOP),PendingIntent.FLAG_IMMUTABLE);
        PendingIntent show=PendingIntent.getActivity(this,1,new Intent(this,Home.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),PendingIntent.FLAG_IMMUTABLE);
        Notification n=new Notification.Builder(this,"live").setSmallIcon(R.drawable.aperture).setContentTitle("AlphaCam")
            .setContentText(mode==0?"Video active":mode==1?"Microphone and video active":"Microphone active").setOngoing(true).setContentIntent(show)
            .addAction(new Notification.Action.Builder(null,"Stop",stop).build()).build();
        try{
            if(Build.VERSION.SDK_INT>=30){
                int types=mode==2?0:ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA;
                if(mode!=0)types|=ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE;
                startForeground(41,n,types);
            }else startForeground(41,n);
            paused=false;retries=0;current=new Link(peer,front,texture,mode);
            if(!current.usb)keepWifiResponsive();
            current.begin();
        }catch(Exception e){end(false,"Open AlphaCam and allow the camera");}
        return START_NOT_STICKY;
    }
    void end(boolean pause,String state){
        Link old=current;current=null;choice.select(0);paused=pause;status=state;
        if(old!=null)old.close();
        releaseWifi();stopForeground(STOP_FOREGROUND_REMOVE);stopSelf();
    }
    public void onDestroy(){
        Link old=current;current=null;if(old!=null){choice.select(0);old.close();status="Stopped";}
        releaseWifi();super.onDestroy();
    }
    final class Link {
        final Pairing pair;
        final int media;
        volatile Voice voice;
        volatile long lastVideo,lastAudio;
        volatile boolean sentVideo;
        final boolean retry=retries>0;
        final ArrayBlockingQueue<byte[]> audio;
        CaptureRequest.Builder focusBuilder;
        volatile boolean highSpeed;
        volatile boolean af,hasLight,lit;
        long lightChange;
        long focusRun;
        int w,h,requested;
        volatile boolean ready;
        final StudioLink effects=new StudioLink(Capture.this);
        Range<Integer> limits;
        long sentBytes;
        volatile int revision;
        String warning="";
        int lastHeight,lastRate,lastFps;
        int targetFps=30, sensorFps=30;

        int dropped;
        String notice="";
        long firstPts=-1;
        int frameCount;
        final boolean selfie;
        final SurfaceTexture screen;
        final Handler main=new Handler(Looper.getMainLooper());
        final HandlerThread thread=new HandlerThread("AlphaCam capture");
        final Handler handler;
        volatile boolean closed;
        volatile Socket socket;
        volatile ServerSocket inbound;
        volatile DatagramSocket discovery;
        final boolean usb;
        volatile long cooldown;
        int applied;
        volatile boolean hasPreview;
        int wantedFps,autoEv,motion=35,shareRate,dimSamples,brightSamples,sendPressure;
        boolean dimMode;
        long switchTime,manualUntil,lastFaceTime,lastMeter,eyeTime;
        int faceX,faceY,continuousMode;
        boolean focusLocked;
        Integer lastAfState;
        int option(int i,int fallback){
            int[] v=effects.getValues();
            return v==null?fallback:v[i];
        }
        void meter(int level,int highlights,int movement){
            handler.post(()->{
                if(closed||!ready||focusBuilder==null)return;
                motion=(motion+movement*2)/3;
                long now=SystemClock.elapsedRealtime();
                boolean adaptive=option(50,1)==1;
                if(!adaptive || lit || option(49,0)!=0)autoEv=0;
                else if(now-lastMeter>=850){
                    autoEv=StreamPolicy.light(level,highlights,autoEv);
                    lastMeter=now;
                }
                cameraLook();
                if(lit || wantedFps!=60 || effects.getRecording()==2 || now-switchTime<6000)return;
                dimSamples=adaptive && level<66 && highlights<5?dimSamples+1:0;
                brightSamples=level>106 && autoEv==0?brightSamples+1:0;
                if(targetFps==60 && dimSamples>=4)changeForLight(true);
                else if(dimMode && (!adaptive || (brightSamples>=10 && now-switchTime>=18000)))changeForLight(false);
            });
        }
        void changeForLight(boolean dark){
            dimMode=dark;dimSamples=brightSamples=autoEv=0;switchTime=SystemClock.elapsedRealtime();
            notice=dark?"  •  Low light 30 FPS":"";
            rebuild(h,requested,dark?30:60);
        }
        // The OS detector is the low power default. An explicit tap takes priority.
        final CameraCaptureSession.CaptureCallback faces=new CameraCaptureSession.CaptureCallback(){
            public void onCaptureCompleted(CameraCaptureSession s,CaptureRequest r,TotalCaptureResult result){
                if(s!=session || !ready || option(51,1)==0 || highSpeed)return;
                lastAfState=result.get(CaptureResult.CONTROL_AF_STATE);
                long now=SystemClock.elapsedRealtime();
                if(now-eyeTime<850 || now-manualUntil<0 || now-lastFaceTime<350)return;
                var list=result.get(CaptureResult.STATISTICS_FACES);
                if(list==null || list.length==0){if(lastFaceTime!=0 && now-lastFaceTime>1800)clearFace();return;}
                android.hardware.camera2.params.Face best=null;
                for(var face:list)if(face.getScore()>=50 && (best==null || face.getBounds().width()>best.getBounds().width()))best=face;
                if(best==null){if(lastFaceTime!=0 && now-lastFaceTime>1800)clearFace();return;}
                var left=best.getLeftEyePosition();var right=best.getRightEyePosition();
                var bounds=best.getBounds();
                boolean eyes=left!=null && right!=null;
                track(eyes?(left.x+right.x)/2:bounds.centerX(),eyes?(left.y+right.y)/2:bounds.top+bounds.height()*2/5,
                    result.get(CaptureResult.CONTROL_AF_STATE));
            }
        };
        void eyes(float u,float v){
            handler.post(()->{
                if(closed || !ready || highSpeed || option(51,1)!=2)return;
                var a=props.get(CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE);
                if(a==null)return;
                float x=u,y=v;
                switch(rotation()){
                    case 1:x=v;y=1-u;break;
                    case 2:x=1-u;y=1-v;break;
                    case 3:x=1-v;y=u;break;
                }
                eyeTime=SystemClock.elapsedRealtime();
                int crop=Math.min(a.height(),a.width()*9/16);
                track(a.left+Math.round(x*a.width()),a.top+(a.height()-crop)/2+Math.round(y*crop),lastAfState);
            });
        }
        void clearFace(){
            lastFaceTime=0;
            if(focusBuilder==null||highSpeed||SystemClock.elapsedRealtime()<manualUntil)return;
            try{
                focusBuilder.set(CaptureRequest.CONTROL_AF_REGIONS,null);
                focusBuilder.set(CaptureRequest.CONTROL_AE_REGIONS,null);
                repeat(focusBuilder,null);
            }catch(Exception ignored){}
        }
        void track(int x,int y,Integer state){
            long now=SystemClock.elapsedRealtime();
            if(now<manualUntil || focusBuilder==null || now-lastFaceTime<320)return;
            var a=props.get(CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE);
            if(a==null)return;
            boolean lost=state!=null && state==CaptureResult.CONTROL_AF_STATE_PASSIVE_UNFOCUSED;
            boolean moved=lastFaceTime==0 || Math.abs(x-faceX)+Math.abs(y-faceY)>a.width()/24;
            lastFaceTime=now;
            if(!moved && !lost)return;
            faceX=x;faceY=y;
            int side=Math.max(2,Math.min(a.width(),a.height())/6);
            int l=Math.max(a.left,Math.min(a.right-side,x-side/2));
            int t=Math.max(a.top,Math.min(a.bottom-side,y-side/2));
            var region=new android.hardware.camera2.params.MeteringRectangle[]{
                new android.hardware.camera2.params.MeteringRectangle(l,t,side,side,900)};
            try{
                Integer n=props.get(CameraCharacteristics.CONTROL_MAX_REGIONS_AF);
                Integer m=props.get(CameraCharacteristics.CONTROL_MAX_REGIONS_AE);
                if(n!=null && n>0)focusBuilder.set(CaptureRequest.CONTROL_AF_REGIONS,region);
                if(m!=null && m>0)focusBuilder.set(CaptureRequest.CONTROL_AE_REGIONS,region);
                if(lost && af && now-lastHunt>2500){
                    lastHunt=now;
                    focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_CANCEL);
                    try{session.capture(focusBuilder.build(),null,handler);}
                    finally{focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_IDLE);}
                }
                repeat(focusBuilder,null);
            }catch(Exception ignored){}
        }
        long lastHunt;
        int appliedNoise=-1,appliedFace=-1;
        int bitrate(){
            int thermal=Build.VERSION.SDK_INT>=29?getSystemService(PowerManager.class).getCurrentThermalStatus():0;
            boolean busy=SystemClock.elapsedRealtime()<cooldown;
            int goal=StreamPolicy.target(h,usb?1:0,thermal,busy?1:0,requested,targetFps);
            if(!usb && requested==0){
                int next=StreamPolicy.share(h,targetFps,motion,option(52,10),option(53,0),busy?1:0,shareRate);
                shareRate=next;goal=Math.min(goal,thermal>=3?next*700000:next*1000000);
            }else shareRate=0;
            warning=thermal>=3?"   •   Heat":busy?"   •   Slow link":!limits.contains(goal)?"   •   Codec limit":"";
            return limits.clamp(goal);
        }
        Socket awaitDesktop()throws Exception{
            String local=Pairing.wifi();
            if(local.isEmpty())throw new IOException("WiFi is off");
            status="WiFi   •   Phone IP   "+local+"\nWaiting for Windows receiver…";
            ServerSocket listener=new ServerSocket();
            inbound=listener;
            acquireMulticast();
            try{
                listener.setReuseAddress(true);
                listener.bind(new InetSocketAddress(Pairing.address(local),Pairing.PORT),4);
                listener.setSoTimeout(60000);
                if(closed)throw new IOException();
                new Thread(()->{
                    DatagramSocket udp=null;
                    try{
                        udp=new DatagramSocket(null);
                        udp.setReuseAddress(true);
                        udp.bind(new InetSocketAddress(Pairing.PORT+1));
                        discovery=udp;udp.setSoTimeout(900);
                        byte[] query="ALPHACAM_FIND_2".getBytes(StandardCharsets.US_ASCII);
                        byte[] answer="ALPHACAM_HERE_2".getBytes(StandardCharsets.US_ASCII);
                        while(!closed && !listener.isClosed()){
                            DatagramPacket pkt=new DatagramPacket(new byte[64],64);
                            try{udp.receive(pkt);}catch(SocketTimeoutException ignored){continue;}
                            InetAddress sender=pkt.getAddress();
                            if(sender==null||(!sender.isSiteLocalAddress()&&!sender.isLinkLocalAddress())||pkt.getLength()!=query.length||
                                !Arrays.equals(query,Arrays.copyOf(pkt.getData(),pkt.getLength())))continue;
                            udp.send(new DatagramPacket(answer,answer.length,sender,pkt.getPort()));
                        }
                    }catch(IOException ignored){}
                    finally{if(udp!=null)udp.close();}
                },"AlphaCam local discovery").start();
                Socket host=listener.accept();
                if((!host.getInetAddress().isSiteLocalAddress()&&!host.getInetAddress().isLinkLocalAddress())||closed){host.close();throw new IOException();}
                return host;
            }finally{
                releaseMulticast();
                listener.close();
                if(discovery!=null){discovery.close();discovery=null;}
            }
        }
        CameraDevice cam;CameraCaptureSession session;
        MediaCodec codec;
        Surface input,preview;
        final ArrayBlockingQueue<byte[]> free=new ArrayBlockingQueue<>(8);
        final ArrayBlockingQueue<Packet> pending=new ArrayBlockingQueue<>(8);
        record Packet(byte[] data,int size,boolean key,long pts,int height,int mbps,int target,int turns,int nominal){}
        int rotation(){
            int display=portrait?0:90;
            Integer sensor=props.get(CameraCharacteristics.SENSOR_ORIENTATION);
            int sensorDegrees=sensor!=null?sensor:(selfie?270:90);
            // The encoder receives the unmirrored sensor buffer.
            return ((sensorDegrees+(selfie?display:-display)+360)%360)/90;
        }
        long gen,prev=-1,tick;
        int fps;
        byte[] config=new byte[0];boolean needIDR=true;
        volatile long lastWrite;
        String camera;
        CameraCharacteristics props;
        Link(Pairing p,boolean f,SurfaceTexture t,int selected){
            media=selected;
            audio=media==0?null:new ArrayBlockingQueue<>(5);
            pair=p;usb="127.0.0.1".equals(p.ip);selfie=f;screen=t;
            h=Quality.height(Capture.this,usb);w=h*16/9;
            requested=Quality.rate(Capture.this,usb,h);
            wantedFps=targetFps=Quality.fps(Capture.this,usb);
            thread.start();handler=new Handler(thread.getLooper());
        }
        void finishFromScreen(boolean pause){if(current==this)end(pause,pause?"Paused":"Stopped");}
        void fail(String msg){main.post(()->{if(current==this && !closed)end(false,msg);});}
        void begin(){
            status="Connecting to PC";
            new Thread(()->{
                try{
                    Socket accepted=usb?new Socket():awaitDesktop();
                    socket=accepted;
                    if(closed){accepted.close();return;}
                    SSLSocket s=pair.open(accepted);socket=s;
                    s.setSendBufferSize(393216);
                    if(closed){s.close();return;}
                    if(pair.mode==2)status="Match on PC   "+pair.check();
                    gen=pair.authenticate(s,Capture.this);
                    if(closed){s.close();return;}
                    if(retry && (!visible || screen!=texture)){fail("Stopped");return;}
                    status="Opening "+(selfie?"front":"rear")+" camera";
                    DataOutputStream out=new DataOutputStream(new BufferedOutputStream(s.getOutputStream(),65536));
                    out.writeInt(w);out.writeInt(h);out.writeByte(media);out.flush();
                    lastWrite=SystemClock.elapsedRealtime();
                    lastAudio=lastVideo=lastWrite;
                    if(media!=2)handler.post(this::prepare);
                    if(media!=0){
                        try{
                            voice=new Voice(getSystemService(AudioManager.class),data->{
                                if(closed)return;
                                if(!audio.offer(data)){voice.recycle(audio.poll());if(!audio.offer(data))voice.recycle(data);}
                            },this::fail);
                            if(closed)return;
                            voice.start();
                        }catch(LinkageError e){fail("Opus unavailable. Choose video only.");return;}
                    }
                    main.postDelayed(this::watchdog,1000);
                    new Thread(()->{
                        try{
                            DataInputStream commands=new DataInputStream(s.getInputStream());
                            while(!closed){
                                if(commands.readLong()!=gen)break;
                                int height=commands.readInt(),rate=commands.readInt();
                                int nominal=commands.readInt(),action=commands.readInt();
                                if(action==6){
                                    effects.receive(commands,height,rate,nominal);
                                    if(media!=2)handler.post(this::cameraLook);
                                    continue;
                                }
                                if(action==7 && effects.getExtended() && media!=2 && height>=0 && height<=10000 && rate>=0 && rate<=10000){
                                    focus(height/10000f,rate/10000f);continue;
                                }
                                if(action<0||action>5 || media==2)break;
                                if(!Quality.valid(height,rate,nominal))break;
                                if(action==0)changeQuality(height,rate,nominal);
                                else if(action==3)focus(.5f,.5f);
                                else if(action>=4)light(action==4);
                                else portrait=action==2;
                            }
                        }catch(IOException ignored){}
                        if(!closed)fail("PC disconnected. Tap Start to reconnect.");
                    },"AlphaCam stop monitor").start();
                    int sequence=0;
                    while(!closed){
                        effects.send(out);
                        if(media!=0){
                            byte[] sound=media==2?audio.poll(200,TimeUnit.MILLISECONDS):audio.poll();
                            if(sound!=null){
                                try{if(closed)return;out.writeByte(1);out.write(sound);out.flush();}
                                finally{voice.recycle(sound);}
                                lastAudio=lastWrite=SystemClock.elapsedRealtime();
                                if(media==2)status="Mic live   •   48 kHz   •   Opus 320 kbps";
                            }
                            if(media==2)continue;
                        }
                        Packet pkt=pending.poll(media==1?5:300,TimeUnit.MILLISECONDS);
                        if(pkt==null)continue;
                        try{
                            long startWrite=SystemClock.elapsedRealtime();
                            out.writeByte(0);out.writeLong(gen);out.writeInt(sequence++);out.writeLong(pkt.pts);
                            out.writeByte(pkt.key?1:0);out.writeInt(pkt.size);out.writeInt(pkt.height);out.writeInt(pkt.mbps);out.writeInt(pkt.target);out.writeByte(pkt.turns);out.writeByte(pkt.nominal);out.writeByte((pkt.turns%2==1?1:0)|(highSpeed?2:0)|(af?4:0)|(hasLight?8:0)|(lit?16:0));out.write(pkt.data,0,pkt.size);out.flush();
                            lastVideo=lastWrite=SystemClock.elapsedRealtime();sentVideo=true;
                            if(!usb){
                                boolean slow=lastWrite-startWrite>Math.max(38,1600/pkt.nominal) || pending.size()>2;
                                sendPressure=Math.max(0,Math.min(8,sendPressure+(slow?2:-1)));
                                if(sendPressure>=5)cooldown=lastWrite+2500;
                            }
                        }finally{free.offer(pkt.data);}
                    }
                }catch(SecurityException e){fail("Pairing declined. Forget on both devices and scan again.");}
                 catch(javax.net.ssl.SSLException e){
                     String msg=e.getMessage();
                     fail(msg!=null && msg.contains("0.9.1")?msg:"Unable to verify PC. Update both apps and check pairing.");
                 }
                 catch(ConnectException e){
                     fail(usb?"Start AlphaCam on Windows (USB) first, then tap Start.":"Could not reach PC. Check private WiFi and firewall.");
                 }
                 catch(SocketTimeoutException e){
                     fail(usb?"Windows USB receiver did not respond.":"No PC receiver found on WiFi. Start Windows AlphaCam first.");
                 }
                 catch(Exception e){fail("Link unavailable. Check the cable or private WiFi and restart.");}
            },"AlphaCam transport").start();
        }
        void watchdog(){
            if(closed)return;
            if(Build.VERSION.SDK_INT>=29 && getSystemService(PowerManager.class).getCurrentThermalStatus()>=PowerManager.THERMAL_STATUS_CRITICAL){
                fail("Phone too hot. Let it cool before restarting.");return;
            }
            if(media!=0 && SystemClock.elapsedRealtime()-lastAudio>4500){fail("Microphone stalled. Check input and restart.");return;}
            long silence=SystemClock.elapsedRealtime()-lastVideo;
            if(lit && silence>1000)light(false);
            if(media!=2 && silence>4500){
                // A blocked WiFi writer can leave a usable encoder producing frames.
                // Retry only a previously authenticated, visible, video only stream.
                if(!usb && media==0 && sentVideo && pair.mode==0 && visible && screen!=null
                    && texture==screen && peer==pair && current==this && retries<2){
                    retries++;close();
                    status="WiFi stalled. Reconnecting to paired PC…";
                    main.postDelayed(()->{
                        if(current!=this)return; // Stop, Pause and surface loss cancel the retry.
                        if(!visible || texture!=screen || peer!=pair || choice.getMode()!=0){
                            end(false,"Stopped");return;
                        }
                        try{
                            current=new Link(pair,selfie,screen,0);
                            current.begin();
                        }catch(RuntimeException e){end(false,"Tap Start to reconnect");}
                    },1000);
                }else fail("Video stalled. Try 720p or reconnect.");
                return;
            }
            main.postDelayed(this::watchdog,1000);
        }
        void close(){
            if(closed)return;
            closed=true;ready=false;
            new Thread(()->{try{if(inbound!=null)inbound.close();if(discovery!=null)discovery.close();if(socket!=null)socket.close();}catch(Exception ignored){}},"AlphaCam disconnect").start();
            Voice mic=voice;if(mic!=null)mic.shutdown();if(audio!=null)audio.clear();
            handler.post(()->{
                releaseEncoder();
                if(cam!=null)cam.close();
                if(preview!=null)preview.release();
                pending.clear();free.clear();thread.quitSafely();
            });
        }
        void releaseEncoder(){
            ready=false;hasPreview=false;lastFaceTime=manualUntil=eyeTime=0;focusLocked=false;lastAfState=null;appliedNoise=appliedFace=-1;revision++;focusRun++;lightChange++;focusBuilder=null;af=false;hasLight=false;lit=false;
            if(session!=null){try{session.stopRepeating();}catch(Exception ignored){}session.close();session=null;}
            if(codec!=null){try{codec.stop();}catch(Exception ignored){}codec.release();codec=null;}
            if(input!=null){input.release();input=null;}
            pending.clear();free.clear();config=new byte[0];needIDR=true;
            firstPts=-1;frameCount=0;dropped=0;
            fps=0;tick=0;sentBytes=0;
        }
        void changeQuality(int height,int mbps,int nominal){
            if(!Quality.valid(height,mbps,nominal)||closed||!ready)return;
            handler.post(()->{
                if(closed||current!=this||!ready)return;
                int previous=requested;
                if(height==h && targetFps==nominal){
                    if(dimMode)notice="";
                    dimMode=false;wantedFps=nominal;
                    requested=mbps;
                    if(!adjustRate()){requested=previous;message("Encoder rejected bitrate");return;}
                    Quality.save(Capture.this,usb,h,requested,dimMode?wantedFps:targetFps);
                    return;
                }
                var map=props.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
                if(map==null||!Arrays.asList(map.getOutputSizes(MediaCodec.class)).contains(new Size(height*16/9,height))){
                    message("Resolution unavailable on this camera");return;
                }
                wantedFps=nominal;dimMode=false;switchTime=SystemClock.elapsedRealtime();autoEv=0;
                lastHeight=h;lastRate=previous;lastFps=targetFps;notice="";
                rebuild(height,mbps,nominal);
            });
        }
        void message(String text){
            main.post(()->{if(current==this)android.widget.Toast.makeText(Capture.this,text,android.widget.Toast.LENGTH_LONG).show();});
        }
        void rebuild(int height,int mbps,int nominal){
            if(closed)return;
            status="Switching to "+height+"p";
            lastVideo=lastWrite=SystemClock.elapsedRealtime();
            releaseEncoder();h=height;w=height*16/9;requested=mbps;targetFps=nominal;
            if(screen!=null&&!screen.isReleased())screen.setDefaultBufferSize(w,h);
            try{openEncoder();configure(preview!=null&&preview.isValid());}
            catch(Exception e){recoverMode();}
        }
        void recoverMode(){
            if(closed)return;
            if(lastHeight!=0){
                int saved=lastHeight;lastHeight=0;
                message("Mode unavailable. Restoring "+saved+"p");
                rebuild(saved,lastRate,lastFps);
            }else if(targetFps==60){
                notice="  •  60 unavailable";
                message("60 FPS unavailable on this lens. Using 30 FPS.");
                rebuild(h,requested,30);
            }else fail("Camera mode unavailable. Select 720p and Auto.");
        }
        boolean adjustRate(){
            int rate=bitrate();
            if(rate==applied)return true;
            Bundle bps=new Bundle();bps.putInt(MediaCodec.PARAMETER_KEY_VIDEO_BITRATE,rate);
            try{codec.setParameters(bps);applied=rate;return true;}
            catch(Exception e){return false;}
        }
        boolean has(int[] options,int value){
            return options!=null && Arrays.stream(options).anyMatch(x->x==value);
        }
        void selectFrameRate(){
            highSpeed=false;sensorFps=targetFps;
            if(targetFps!=60)return;
            var normal=props.get(CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES);
            if(normal!=null && Arrays.stream(normal).anyMatch(r->r.getLower()>=30 && r.getUpper()==60))return;
            var map=props.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
            Size size=new Size(w,h);
            if(Build.VERSION.SDK_INT>=29 && map!=null && Arrays.asList(map.getHighSpeedVideoSizes()).contains(size)
                && Arrays.stream(map.getHighSpeedVideoFpsRangesFor(size)).anyMatch(r->r.getLower()==120&&r.getUpper()==120)){
                highSpeed=true;sensorFps=120;
            }else{
                targetFps=sensorFps=30;
                notice="  •  60 unavailable";
                message("No fixed high speed capture on this lens. Using 30 FPS.");
            }
        }
        void openEncoder() throws Exception{
                selectFrameRate();
                MediaFormat f=MediaFormat.createVideoFormat("video/avc",w,h);
                f.setInteger(MediaFormat.KEY_COLOR_FORMAT,MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
                
                f.setInteger(MediaFormat.KEY_FRAME_RATE,targetFps);
                f.setInteger(MediaFormat.KEY_PRIORITY,0);
                if(Build.VERSION.SDK_INT>=29 && highSpeed)f.setFloat(MediaFormat.KEY_MAX_FPS_TO_ENCODER,60f);
                f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL,1);
                if(Build.VERSION.SDK_INT>=29)f.setInteger(MediaFormat.KEY_MAX_B_FRAMES,0);
                f.setInteger(MediaFormat.KEY_COLOR_STANDARD,MediaFormat.COLOR_STANDARD_BT709);
                f.setInteger(MediaFormat.KEY_COLOR_RANGE,MediaFormat.COLOR_RANGE_LIMITED);
                f.setInteger(MediaFormat.KEY_COLOR_TRANSFER,MediaFormat.COLOR_TRANSFER_SDR_VIDEO);
                for(MediaCodecInfo ci:new MediaCodecList(MediaCodecList.REGULAR_CODECS).getCodecInfos()){
                    if(!ci.isEncoder()||(Build.VERSION.SDK_INT>=29 && !ci.isHardwareAccelerated() && h>720)||!Arrays.asList(ci.getSupportedTypes()).contains("video/avc"))continue;
                    var cap=ci.getCapabilitiesForType("video/avc");
                    if(!cap.getVideoCapabilities().areSizeAndRateSupported(w,h,targetFps))continue;
                    if(Arrays.stream(cap.colorFormats).noneMatch(x->x==MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface))continue;
                    limits=cap.getVideoCapabilities().getBitrateRange();
                    if(Build.VERSION.SDK_INT>=29 && Arrays.stream(cap.profileLevels).anyMatch(p->p.profile==MediaCodecInfo.CodecProfileLevel.AVCProfileHigh))
                        f.setInteger(MediaFormat.KEY_PROFILE,MediaCodecInfo.CodecProfileLevel.AVCProfileHigh);
                    if(cap.getEncoderCapabilities().isBitrateModeSupported(MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR))
                        f.setInteger(MediaFormat.KEY_BITRATE_MODE,MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR);
                    else if(cap.getEncoderCapabilities().isBitrateModeSupported(MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_VBR))
                        f.setInteger(MediaFormat.KEY_BITRATE_MODE,MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_VBR);
                    codec=MediaCodec.createByCodecName(ci.getName());break;
                }
                if(codec==null)throw new IOException("No AVC mode");
                applied=bitrate();f.setInteger(MediaFormat.KEY_BIT_RATE,applied);
                for(int i=0;i<8;i++)free.offer(new byte[524288]);
                codec.setCallback(new Encoder(),handler);
                try{codec.configure(f,null,null,MediaCodec.CONFIGURE_FLAG_ENCODE);}
                catch(IllegalArgumentException|MediaCodec.CodecException error){
                    codec.reset();codec.setCallback(new Encoder(),handler);
                    if(Build.VERSION.SDK_INT>=29){
                        f.removeKey(MediaFormat.KEY_PROFILE);f.removeKey(MediaFormat.KEY_BITRATE_MODE);
                    }else{
                        f=MediaFormat.createVideoFormat("video/avc",w,h);
                        f.setInteger(MediaFormat.KEY_COLOR_FORMAT,MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
                        f.setInteger(MediaFormat.KEY_FRAME_RATE,targetFps);
                        f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL,1);
                        f.setInteger(MediaFormat.KEY_BIT_RATE,applied);
                    }
                    codec.configure(f,null,null,MediaCodec.CONFIGURE_FLAG_ENCODE);
                }
                input=codec.createInputSurface();codec.start();
        }
        void prepare(){
            if(closed)return;
            try{
                CameraManager cm=getSystemService(CameraManager.class);
                int facing=selfie?CameraCharacteristics.LENS_FACING_FRONT:CameraCharacteristics.LENS_FACING_BACK;
                double best=-1;
                for(String id:cm.getCameraIdList()){
                    CameraCharacteristics c=cm.getCameraCharacteristics(id);
                    if(!Objects.equals(c.get(CameraCharacteristics.LENS_FACING),facing))continue;
                    var map=c.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
                    if(map==null)continue;
                    Size[] outputs=map.getOutputSizes(MediaCodec.class);
                    if(outputs==null || !Arrays.asList(outputs).contains(new Size(w,h)))continue;
                    var area=c.get(CameraCharacteristics.SENSOR_INFO_PHYSICAL_SIZE);
                    var mm=c.get(CameraCharacteristics.LENS_INFO_AVAILABLE_FOCAL_LENGTHS);
                    double score=area==null?1:area.getWidth()*area.getHeight();
                    if(!selfie && mm!=null && mm.length>0 && area!=null){
                        double equivalent=36.0*mm[0]/area.getWidth();
                        if(equivalent>=20&&equivalent<=35)score+=100;
                    }
                    if(score>best){best=score;camera=id;props=c;}
                }
                if(camera==null && h==1080){
                    h=720;w=1280;targetFps=30;requested=0;
                    message("Using 720p at 30 FPS on this camera");
                    prepare();return;
                }
                if(camera==null){fail("HD video unavailable. Try the other lens.");return;}
                try{openEncoder();}
                catch(Exception e){
                    if(targetFps!=60){
                        if(h==720)throw e;
                        releaseEncoder();h=720;w=1280;requested=0;camera=null;
                        message("Using 720p on this encoder");prepare();return;
                    }
                    releaseEncoder();targetFps=30;notice="  •  60 unavailable";openEncoder();
                }
                if(screen!=null && !screen.isReleased()){
                    var sizes=props.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP).getOutputSizes(SurfaceTexture.class);
                    Size chosen=Arrays.asList(sizes).contains(new Size(w,h))?new Size(w,h):null;
                    if(chosen!=null){
                        previewWidth=chosen.getWidth();previewHeight=chosen.getHeight();
                        screen.setDefaultBufferSize(previewWidth,previewHeight);preview=new Surface(screen);
                    }
                }
                if(checkSelfPermission(Manifest.permission.CAMERA)!=PackageManager.PERMISSION_GRANTED){fail("Camera permission required");return;}
                cm.openCamera(camera,new CameraDevice.StateCallback(){
                    public void onOpened(CameraDevice c){if(closed){c.close();return;}cam=c;configure(preview!=null);}
                    public void onDisconnected(CameraDevice c){c.close();fail("Camera unavailable. Tap Start to retry.");}
                    public void onError(CameraDevice c,int error){c.close();fail("Camera busy or disabled. Close other camera apps.");}
                },handler);
            }catch(Exception e){fail("Cannot open this camera mode. Try 720p.");}
        }
        void configure(boolean withPreview){
            if(closed)return;
            try{
                final int version=revision;
                List<Surface> targets=new ArrayList<>();targets.add(input);
                if(withPreview)targets.add(preview);
                CaptureRequest.Builder req=cam.createCaptureRequest(CameraDevice.TEMPLATE_RECORD);
                int[] rotateModes=Build.VERSION.SDK_INT>=31?props.get(CameraCharacteristics.SCALER_AVAILABLE_ROTATE_AND_CROP_MODES):null;
                if(Build.VERSION.SDK_INT>=31 && rotateModes!=null && Arrays.stream(rotateModes).anyMatch(m->m==CaptureRequest.SCALER_ROTATE_AND_CROP_NONE))
                    req.set(CaptureRequest.SCALER_ROTATE_AND_CROP,CaptureRequest.SCALER_ROTATE_AND_CROP_NONE);
                for(Surface s:targets)req.addTarget(s);
                var ranges=props.get(CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES);
                int[] focusModes=props.get(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES);
                continuousMode=has(focusModes,CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO)
                    ?CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO:CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE;
                boolean continuous=has(focusModes,continuousMode);
                if(continuous)req.set(CaptureRequest.CONTROL_AF_MODE,continuousMode);
                if(highSpeed)req.set(CaptureRequest.CONTROL_AE_TARGET_FPS_RANGE,new Range<>(sensorFps,sensorFps));
                else {
                    if(ranges!=null)Arrays.stream(ranges).filter(r->r.getUpper()==targetFps).max(Comparator.comparingInt(r->r.getLower()))
                        .ifPresent(r->req.set(CaptureRequest.CONTROL_AE_TARGET_FPS_RANGE,r));

                    if(has(props.get(CameraCharacteristics.EDGE_AVAILABLE_EDGE_MODES),CaptureRequest.EDGE_MODE_HIGH_QUALITY))
                        req.set(CaptureRequest.EDGE_MODE,CaptureRequest.EDGE_MODE_HIGH_QUALITY);
                    if(has(props.get(CameraCharacteristics.NOISE_REDUCTION_AVAILABLE_NOISE_REDUCTION_MODES),CaptureRequest.NOISE_REDUCTION_MODE_FAST))
                        req.set(CaptureRequest.NOISE_REDUCTION_MODE,CaptureRequest.NOISE_REDUCTION_MODE_FAST);
                    if(targetFps==30 && has(props.get(CameraCharacteristics.TONEMAP_AVAILABLE_TONE_MAP_MODES),CaptureRequest.TONEMAP_MODE_HIGH_QUALITY))
                        req.set(CaptureRequest.TONEMAP_MODE,CaptureRequest.TONEMAP_MODE_HIGH_QUALITY);
                    if(has(props.get(CameraCharacteristics.CONTROL_AE_AVAILABLE_ANTIBANDING_MODES),CaptureRequest.CONTROL_AE_ANTIBANDING_MODE_AUTO))
                        req.set(CaptureRequest.CONTROL_AE_ANTIBANDING_MODE,CaptureRequest.CONTROL_AE_ANTIBANDING_MODE_AUTO);
                    else if(has(props.get(CameraCharacteristics.CONTROL_AE_AVAILABLE_ANTIBANDING_MODES),CaptureRequest.CONTROL_AE_ANTIBANDING_MODE_50HZ))
                        req.set(CaptureRequest.CONTROL_AE_ANTIBANDING_MODE,CaptureRequest.CONTROL_AE_ANTIBANDING_MODE_50HZ);
                    if(has(props.get(CameraCharacteristics.CONTROL_AVAILABLE_VIDEO_STABILIZATION_MODES),CaptureRequest.CONTROL_VIDEO_STABILIZATION_MODE_OFF))
                        req.set(CaptureRequest.CONTROL_VIDEO_STABILIZATION_MODE,CaptureRequest.CONTROL_VIDEO_STABILIZATION_MODE_OFF);
                }
                var cb=new CameraCaptureSession.StateCallback(){
                    public void onConfigured(CameraCaptureSession s){
                        if(closed||version!=revision){s.close();return;}session=s;
                        try{
                            if(s instanceof CameraConstrainedHighSpeedCaptureSession fast)
                                fast.setRepeatingBurst(fast.createHighSpeedRequestList(req.build()),null,handler);
                            else {
                                s.setRepeatingRequest(req.build(),faces,handler);
                                focusBuilder=req;
                                af=continuous && has(props.get(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES),CaptureRequest.CONTROL_AF_MODE_AUTO);
                            }
                            focusBuilder=req;hasPreview=withPreview;
                            appliedLook=appliedEv=0;
                            cameraLook();
                            hasLight=Boolean.TRUE.equals(props.get(CameraCharacteristics.FLASH_INFO_AVAILABLE));
                            Log.i("AlphaPerf","Session "+w+"x"+h+" sensor target "+sensorFps+" output target "+targetFps);
                        }
                        catch(Exception e){recoverMode();}
                    }
                    public void onConfigureFailed(CameraCaptureSession s){
                        s.close();if(closed||version!=revision)return;if(withPreview)configure(false);else recoverMode();
                    }
                };
                if(highSpeed)cam.createConstrainedHighSpeedCaptureSession(targets,cb,handler);
                else cam.createCaptureSession(targets,cb,handler);
            }catch(Exception e){Log.w("AlphaPerf","Session rejected "+e.getClass().getSimpleName());if(withPreview)configure(false);else recoverMode();}
        }
        void repeat(CaptureRequest.Builder req,CameraCaptureSession.CaptureCallback cb)throws CameraAccessException{
            if(session instanceof CameraConstrainedHighSpeedCaptureSession fast)
                fast.setRepeatingBurst(fast.createHighSpeedRequestList(req.build()),cb,handler);
            else session.setRepeatingRequest(req.build(),cb==null?faces:cb,handler);
        }
        int appliedLook,appliedEv;
        // Apply supported Camera2 looks to preview and encoder together.
        void cameraLook(){
            int[] values=effects.getValues();
            if(closed || session==null || focusBuilder==null || values==null)return;
            int look=values[48],ev=values[49];
            if(values[51]==0 && (highSpeed || !af)){
                effects.update(51,1);
                message("Focus lock unavailable. Try the rear camera at 30 FPS.");
                values=effects.getValues();
            }
            if(!highSpeed){
                boolean lock=values[51]==0;
                if(af && lock!=focusLocked){
                    try{
                        ++focusRun;
                        manualUntil=lastFaceTime=0;
                        focusBuilder.set(CaptureRequest.CONTROL_AF_MODE,continuousMode);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_REGIONS,null);
                        focusBuilder.set(CaptureRequest.CONTROL_AE_REGIONS,null);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,lock
                            ?CaptureRequest.CONTROL_AF_TRIGGER_START:CaptureRequest.CONTROL_AF_TRIGGER_CANCEL);
                        session.capture(focusBuilder.build(),null,handler);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_IDLE);
                        repeat(focusBuilder,null);
                        focusLocked=lock;
                    }catch(Exception e){
                        focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_IDLE);
                        effects.update(51,focusLocked?0:1);
                        message("Focus mode unavailable on this camera");
                    }
                }
                if(values[50]==0 || values[49]!=0)autoEv=0;
                ev+=autoEv;
                int[] modes=props.get(CameraCharacteristics.STATISTICS_INFO_AVAILABLE_FACE_DETECT_MODES);
                int detector=values[51]==0?0:has(modes,2)?2:has(modes,1)?1:0;
                int[] noiseModes=props.get(CameraCharacteristics.NOISE_REDUCTION_AVAILABLE_NOISE_REDUCTION_MODES);
                int noise=values[50]!=0 && targetFps==30 && autoEv>0 && has(noiseModes,2)?2:has(noiseModes,1)?1:0;
                if(detector!=appliedFace || noise!=appliedNoise){
                    try{
                        if(has(modes,detector))focusBuilder.set(CaptureRequest.STATISTICS_FACE_DETECT_MODE,detector);
                        if(has(noiseModes,noise))focusBuilder.set(CaptureRequest.NOISE_REDUCTION_MODE,noise);
                        repeat(focusBuilder,null);appliedFace=detector;appliedNoise=noise;
                        if(values[51]==0 && lastFaceTime!=0)clearFace();
                    }catch(Exception ignored){
                        focusBuilder.set(CaptureRequest.STATISTICS_FACE_DETECT_MODE,null);
                        focusBuilder.set(CaptureRequest.NOISE_REDUCTION_MODE,null);
                    }
                }
            }
            if(highSpeed || !has(props.get(CameraCharacteristics.CONTROL_AVAILABLE_EFFECTS),look))look=0;
            Range<Integer> range=props.get(CameraCharacteristics.CONTROL_AE_COMPENSATION_RANGE);
            ev=highSpeed || range==null?0:range.clamp(ev);
            if(look!=appliedLook || ev!=appliedEv){
                try{
                    focusBuilder.set(CaptureRequest.CONTROL_EFFECT_MODE,look);
                    focusBuilder.set(CaptureRequest.CONTROL_AE_EXPOSURE_COMPENSATION,ev);
                    repeat(focusBuilder,null);appliedLook=look;appliedEv=ev;
                }catch(Exception e){
                    focusBuilder.set(CaptureRequest.CONTROL_EFFECT_MODE,appliedLook);
                    focusBuilder.set(CaptureRequest.CONTROL_AE_EXPOSURE_COMPENSATION,appliedEv);
                }
            }
            if(values[48]!=appliedLook)effects.update(48,appliedLook);
            if(autoEv==0 && values[49]!=appliedEv)effects.update(49,appliedEv);
        }
        void light(boolean on){
            handler.post(()->{
                if(closed || !ready || !hasLight || focusBuilder==null || session==null || on==lit)return;
                try{
                    final long change=++lightChange;
                    focusBuilder.set(CaptureRequest.CONTROL_AE_MODE,CaptureRequest.CONTROL_AE_MODE_ON);
                    focusBuilder.set(CaptureRequest.FLASH_MODE,on?CaptureRequest.FLASH_MODE_TORCH:CaptureRequest.FLASH_MODE_OFF);
                    repeat(focusBuilder,on?new CameraCaptureSession.CaptureCallback(){
                        int remaining=12;
                        @Override public void onCaptureCompleted(CameraCaptureSession s,CaptureRequest r,TotalCaptureResult result){
                            if(s!=session || !lit || change!=lightChange || --remaining!=0)return;
                            Integer actual=result.get(CaptureResult.FLASH_MODE);
                            if(actual!=null && actual!=CaptureResult.FLASH_MODE_TORCH){
                                light(false);message("Flash unavailable in this mode. Try 30 FPS.");
                            }else try{repeat(focusBuilder,null);}catch(Exception ignored){}
                        }
                    }:null);
                    lit=on;
                }catch(Exception error){
                    try{
                        focusBuilder.set(CaptureRequest.FLASH_MODE,CaptureRequest.FLASH_MODE_OFF);
                        repeat(focusBuilder,null);lit=false;
                        message("Flash unavailable in this mode. Try 30 FPS.");
                    }catch(Exception cannotTurnOff){fail("Stopped video to switch off the flash");}
                }
            });
        }
        void focus(float u,float v){
            handler.post(()->{
                if(closed||!ready)return;
                if(highSpeed && wantedFps==60 && effects.getRecording()!=2 && !lit){
                    changeForLight(true);notice="  •  30 FPS for focus";
                    handler.postDelayed(()->{if(!highSpeed && ready)focus(u,v);},1100);
                    return;
                }
                if(!af || highSpeed || focusBuilder==null){message(highSpeed?"Camera managed focus at high speed. Use 30 FPS for tap focus.":"Focus unavailable on this lens");return;}
                manualUntil=SystemClock.elapsedRealtime()+3200;lastFaceTime=0;
                long token=++focusRun;
                try{
                    CaptureRequest.Builder req=focusBuilder;
                    req.set(CaptureRequest.CONTROL_AE_REGIONS,null);
                    req.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_CANCEL);
                    session.capture(req.build(),null,handler);
                    android.graphics.Rect a=props.get(CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE);
                    Integer n=props.get(CameraCharacteristics.CONTROL_MAX_REGIONS_AF);
                    if(a!=null && n!=null && n>0){
                        float x=u,y=v;
                        switch(rotation()){
                            case 1:x=v;y=1-u;break;
                            case 2:x=1-u;y=1-v;break;
                            case 3:x=1-v;y=u;break;
                        }
                        int side=Math.max(2,a.width()/10);
                        int crop=Math.min(a.height(),a.width()*9/16);
                        int left=a.left+Math.round(x*(a.width()-side));
                        int top=a.top+(a.height()-crop)/2+Math.round(y*(crop-side));
                        req.set(CaptureRequest.CONTROL_AF_REGIONS,new android.hardware.camera2.params.MeteringRectangle[]{
                            new android.hardware.camera2.params.MeteringRectangle(left,top,side,side,900)});
                    }
                    req.set(CaptureRequest.CONTROL_AF_MODE,CaptureRequest.CONTROL_AF_MODE_AUTO);
                    req.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_START);
                    session.capture(req.build(),null,handler);
                    req.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_IDLE);
                    session.setRepeatingRequest(req.build(),null,handler);
                    if(focusLocked){message("Focus locked. Tap again to refocus.");return;}
                    message("Focusing. Autofocus resumes in 3 seconds.");
                }catch(Exception error){message("Focus request unavailable");}
                handler.postDelayed(()->{
                    if(closed||token!=focusRun||focusBuilder==null)return;
                    try{
                        focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_CANCEL);
                        session.capture(focusBuilder.build(),null,handler);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_REGIONS,null);
                        focusBuilder.set(CaptureRequest.CONTROL_AE_REGIONS,null);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_MODE,continuousMode);
                        focusBuilder.set(CaptureRequest.CONTROL_AF_TRIGGER,CaptureRequest.CONTROL_AF_TRIGGER_IDLE);
                        repeat(focusBuilder,null);
                    }catch(Exception e){message("Restart video to reset focus");}
                },3000);
            });
        }
        void keyframe(){
            needIDR=true;
            Bundle params=new Bundle();params.putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME,0);
            codec.setParameters(params);
        }
        final class Encoder extends MediaCodec.Callback {
            public void onInputBufferAvailable(MediaCodec c,int idx){}
            public void onError(MediaCodec c,MediaCodec.CodecException e){if(c==codec&&!closed)recoverMode();}
            public void onOutputFormatChanged(MediaCodec c,MediaFormat format){
                if(closed||c!=codec)return;
                try{
                    ByteArrayOutputStream bytes=new ByteArrayOutputStream();
                    for(String k:new String[]{"csd-0","csd-1"}){
                        ByteBuffer b=format.getByteBuffer(k);
                        if(b!=null){byte[] a=new byte[b.remaining()];b.get(a);bytes.write(a);}
                    }
                    config=bytes.toByteArray();needIDR=true;
                }catch(Exception e){fail("Unsupported AVC format");}
            }
            public void onOutputBufferAvailable(MediaCodec c,int i,MediaCodec.BufferInfo info){
                if(closed||c!=codec)return;
                try{
                    if(info.size==0 || (info.flags&MediaCodec.BUFFER_FLAG_CODEC_CONFIG)!=0)return;
                    boolean key=(info.flags&MediaCodec.BUFFER_FLAG_KEY_FRAME)!=0;
                    if(needIDR&&!key)return;
                    if(info.presentationTimeUs<=prev){keyframe();return;}
                    byte[] slot=free.poll();
                    if(slot==null){
                        dropped++;cooldown=SystemClock.elapsedRealtime()+8000;Packet p;while((p=pending.poll())!=null)free.offer(p.data);
                        keyframe();return;
                    }
                    int head=key?config.length:0;
                    if(info.size>3145728-head){fail("Video packet too large. Try 720p.");return;}
                    if(info.size>slot.length-head)slot=new byte[head+info.size];
                    if(key)System.arraycopy(config,0,slot,0,head);
                    ByteBuffer b=c.getOutputBuffer(i);b.position(info.offset);b.limit(info.offset+info.size);
                    b.get(slot,head,info.size);
                    prev=info.presentationTimeUs;needIDR=false;
                    if(!ready){
                        Quality.save(Capture.this,usb,h,requested,dimMode?wantedFps:targetFps);
                        lastHeight=0;ready=true;
                    }
                    if(!pending.offer(new Packet(slot,head+info.size,key,prev,h,requested,applied,rotation(),targetFps))){
                        dropped++;cooldown=SystemClock.elapsedRealtime()+3000;free.offer(slot);keyframe();return;
                    }
                    if(firstPts<0)firstPts=prev;
                    frameCount++;
                    sentBytes+=head+info.size;
                    long now=SystemClock.elapsedRealtime();fps++;
                    if(tick==0)tick=now;
                    if(now-tick>=1000){
                        if(!adjustRate())warning="   •   Rate change failed";
                        double measured=sentBytes*8.0/(now-tick)/1000;
                        status=String.format(Locale.US,"%s   •   %dp   •   %.1f FPS%n%.1f Mbps   /   %.1f target%s",
                            usb?"USB":"WiFi",h,StreamPolicy.tenths(fps,now-tick)/10.0,measured,applied/1e6,warning);
                        status+=notice+(media==1?"   •   Mic live":"");
                        double rate=(frameCount-1)*1e6/Math.max(1L,prev-firstPts);
                        Log.i("AlphaPerf",String.format(Locale.US,"Encoded %.2f fps, %.2f Mbps, queue resets %d",rate,measured,dropped));
                        fps=0;tick=now;sentBytes=0;
                    }
                }catch(Exception e){fail("Encoder interrupted. Restart capture.");}
                finally{try{c.releaseOutputBuffer(i,false);}catch(Exception ignored){}}
            }
        }
    }
}

