package app.alphacam.mobile

import android.content.Context
import android.graphics.Bitmap
import android.os.Build
import android.os.PowerManager
import android.os.SystemClock
import android.view.TextureView
import com.google.mediapipe.framework.image.BitmapImageBuilder
import com.google.mediapipe.tasks.components.containers.NormalizedLandmark
import com.google.mediapipe.tasks.core.BaseOptions
import com.google.mediapipe.tasks.vision.core.RunningMode
import com.google.mediapipe.tasks.vision.facelandmarker.FaceLandmarker
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.math.abs
import kotlin.math.hypot
import kotlin.math.roundToInt

/** One outstanding preview, no images stored. Only compact locations leave the phone. */
internal class LookTracker {
    private val worker=Executors.newSingleThreadExecutor()
    private val busy=AtomicBoolean()
    @Volatile private var closed=false
    @Volatile private var next=0L
    private var face:FaceLandmarker?=null
    private var hands:HandLandmarker?=null
    private var candidate=0
    private var previous=0
    private var lastReaction=0L
    private var lastHand=0L
    private var faceRetry=0L
    private var handRetry=0L
    private fun base(name:String)=BaseOptions.builder().setModelAssetPath(name+"_landmarker.task").build()
    private fun faceModel(ctx:Context)=face?:FaceLandmarker.createFromOptions(ctx,
        FaceLandmarker.FaceLandmarkerOptions.builder().setBaseOptions(base("face"))
            .setNumFaces(1).setRunningMode(RunningMode.VIDEO).build()).also{face=it}
    private fun handModel(ctx:Context)=hands?:HandLandmarker.createFromOptions(ctx,
        HandLandmarker.HandLandmarkerOptions.builder().setBaseOptions(base("hand"))
            .setNumHands(2).setRunningMode(RunningMode.VIDEO).build()).also{hands=it}
    fun sample(view:TextureView,link:Capture.Link,vertical:Boolean){
        val now=SystemClock.elapsedRealtime()
        val v=link.effects.values?:return
        if(closed || now<next || !link.hasPreview || !view.isAvailable || !busy.compareAndSet(false,true))return
        val revision=link.revision
        val ctx=view.context.applicationContext
        val hot=Build.VERSION.SDK_INT>=29 && ctx.getSystemService(PowerManager::class.java).currentThermalStatus>=3
        val wantFace=v[51]==2 || v[56]!=0 || v[57]!=0 || v[58]!=0 || v[61]!=0 || v[55]!=0
        val wantHands=v[59]!=0
        val side=if(hot)256 else 384
        val bitmap=try{if(vertical)view.getBitmap(side*9/16,side) else view.getBitmap(side,side*9/16)}
            catch(_:RuntimeException){null}
        if(bitmap==null){busy.set(false);return}
        worker.execute{
            val p=IntArray(20)
            p[19]=if(vertical)1 else 0
            try{
                if(!wantFace){face?.close();face=null}
                if(!wantHands){hands?.close();hands=null;candidate=0;previous=0}
                val image=BitmapImageBuilder(bitmap).build()
                try{
                    if(wantFace && now>=faceRetry){
                        try{
                            val points=faceModel(ctx).detectForVideo(image,now).faceLandmarks().firstOrNull()
                            if(points!=null && points.size>=478){
                                measure(points,p)
                                if(v[51]==2 && !closed && vertical==Capture.portrait && revision==link.revision)link.eyes((p[8]+p[10])/20000f,(p[9]+p[11])/20000f)
                            }
                        }catch(_:Exception){faceRetry=now+10000;face?.close();face=null}
                        catch(_:LinkageError){faceRetry=Long.MAX_VALUE}
                    }
                    if(wantHands && now>=handRetry && now-lastHand>=130){
                        lastHand=now
                        try{
                            val detected=handModel(ctx).detectForVideo(image,now).landmarks()
                            val pose=gesture(detected)
                            if(pose==candidate && pose!=previous){
                                if(pose!=0 && now-lastReaction>1800){
                                    p[16]=pose;lastReaction=now
                                    p[17]=scale(detected.map{it[8].x()}.average().toFloat())
                                    p[18]=scale(detected.map{it[8].y()}.average().toFloat())
                                }
                                previous=pose
                            }
                            candidate=pose
                        }catch(_:Exception){handRetry=now+10000;hands?.close();hands=null}
                        catch(_:LinkageError){handRetry=Long.MAX_VALUE}
                    }
                }finally{image.close()}
                if(!closed && Capture.current===link && vertical==Capture.portrait && revision==link.revision){
                    link.effects.tracking.set(p)
                    link.effects.detectorWarning=(wantFace && now<faceRetry)||(wantHands && now<handRetry)
                }
            }catch(_:Exception){link.effects.detectorWarning=true;faceRetry=now+10000;handRetry=faceRetry}
            catch(_:LinkageError){link.effects.detectorWarning=true;faceRetry=Long.MAX_VALUE;handRetry=faceRetry}
            finally{
                if(!bitmap.isRecycled)bitmap.recycle()
                val end=SystemClock.elapsedRealtime()
                next=maxOf(now+(if(hot)330L else 90L),end+(end-now)/2)
                busy.set(false)
            }
        }
    }
    private fun scale(v:Float)=(v.coerceIn(0f,1f)*10000).roundToInt()
    private fun measure(f:List<NormalizedLandmark>,p:IntArray){
        p[0]=scale(f.minOf{it.x()});p[1]=scale(f.minOf{it.y()})
        p[2]=scale(f.maxOf{it.x()});p[3]=scale(f.maxOf{it.y()})
        fun eye(i:Int,iris:Int,a:Int,b:Int,top:Int,bottom:Int){
            p[4+2*i]=scale(f[iris].x());p[5+2*i]=scale(f[iris].y())
            p[8+2*i]=scale((f[a].x()+f[b].x())/2)
            p[9+2*i]=scale((f[top].y()+f[bottom].y())/2)
            p[12+i]=scale(abs(f[a].x()-f[b].x()))
            p[14+i]=scale(abs(f[top].y()-f[bottom].y()))
        }
        eye(0,468,33,133,159,145);eye(1,473,362,263,386,374)
    }
    private fun gesture(h:List<List<NormalizedLandmark>>):Int{
        if(h.isEmpty() || h.any{it.size<21})return 0
        fun gap(a:NormalizedLandmark,b:NormalizedLandmark)=hypot(a.x()-b.x(),a.y()-b.y())
        val a=h[0]
        val palm=gap(a[0],a[9]).coerceAtLeast(.03f)
        if(h.size==2){
            val b=h[1]
            val span=(palm+gap(b[0],b[9]))/2
            if(gap(a[8],b[8])<span*.72f && gap(a[4],b[4])<span*.75f &&
                (a[4].y()+b[4].y()-a[8].y()-b[8].y())>span*.55f && gap(a[0],b[0])>span)return 1
        }
        fun up(i:Int)=gap(a[i],a[0])>gap(a[i-2],a[0])*1.24f
        if(up(8)&&up(12)&&!up(16)&&!up(20)&&gap(a[8],a[12])>palm*.4f)return 2
        if(!up(8)&&!up(12)&&!up(16)&&!up(20)&&a[4].y()+palm*.32f<a[5].y()&&a[4].y()<a[3].y())return 3
        return 0
    }
    fun close(){
        closed=true
        worker.execute{
            try{face?.close()}catch(_:RuntimeException){android.util.Log.w("AlphaCam","Face tracker close failed")}
            try{hands?.close()}catch(_:RuntimeException){android.util.Log.w("AlphaCam","Hand tracker close failed")}
            face=null;hands=null
        }
        worker.shutdown()
    }
}
