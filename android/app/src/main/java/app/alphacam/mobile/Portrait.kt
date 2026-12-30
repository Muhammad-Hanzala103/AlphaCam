package app.alphacam.mobile

import ai.onnxruntime.*
import android.graphics.Bitmap
import android.os.Build
import android.os.PowerManager
import android.os.SystemClock
import android.view.TextureView
import java.nio.FloatBuffer
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

// Only one small AI input and one pending matte. No camera frame queue.
internal class Portrait {
    private val worker=Executors.newSingleThreadExecutor()
    private val busy=AtomicBoolean()
    private var session:OrtSession?=null
    private var bitmap:Bitmap?=null
    @Volatile private var next=0L
    @Volatile private var active=false
    private val pixels by lazy { IntArray(65536) }
    private val rgb by lazy { FloatArray(65536*3) }
    fun sample(view:TextureView,link:StudioLink?,visible:Boolean) {
        val v=link?.values
        if(!visible || link==null || v==null || v[1]!=1 || (v[0] !in 1..5 && v[2]==0)){
            if(active){active=false;worker.execute{session?.close();session=null}}
            return
        }
        val now=SystemClock.elapsedRealtime()
        if(now<next || !view.isAvailable || !busy.compareAndSet(false,true))return
        active=true
        val vertical=Capture.portrait
        val revision=Capture.current?.revision
        val context=view.context.applicationContext
        val thermal=if(Build.VERSION.SDK_INT>=29)context.getSystemService(PowerManager::class.java).currentThermalStatus else 0
        val b=bitmap?:Bitmap.createBitmap(256,256,Bitmap.Config.ARGB_8888).also{bitmap=it}
        try {
            view.getBitmap(b)
        }catch(e:RuntimeException){busy.set(false);return}
        worker.execute{
            try {
                val env=OrtEnvironment.getEnvironment()
                val model=session?:OrtSession.SessionOptions().use{opts->
                    opts.setIntraOpNumThreads(1);opts.setInterOpNumThreads(1)
                    env.createSession(context.assets.open("person.onnx").use{it.readBytes()},opts)
                }.also{session=it}
                b.getPixels(pixels,0,256,0,0,256,256)
                for(i in pixels.indices){
                    val px=pixels[i]
                    rgb[i]=(px shr 16 and 255)/255f
                    rgb[i+65536]=(px shr 8 and 255)/255f
                    rgb[i+131072]=(px and 255)/255f
                }
                OnnxTensor.createTensor(env,FloatBuffer.wrap(rgb),longArrayOf(1,3,256,256)).use{tensor->
                    model.run(mapOf("pixel_values" to tensor)).use{result->
                        val alpha=(result[0] as OnnxTensor).floatBuffer
                        val m=ByteArray(65536){(alpha.get()*255f).toInt().coerceIn(0,255).toByte()}
                        if(active && Capture.current?.effects===link && vertical==Capture.portrait && Capture.current?.revision==revision)link.mask.set(m)
                    }
                }
                val end=SystemClock.elapsedRealtime()
                next=end+maxOf(StreamPolicy.portraitInterval(end-now,thermal),if(v[53]!=0)180L else if(v[54]==0)120L else 45L)
            }catch(e:Exception){fallback(link)}
             catch(e:LinkageError){fallback(link)}
            finally {busy.set(false)}
        }
    }
    private fun fallback(link:StudioLink){
        link.update(1,0)
        next=SystemClock.elapsedRealtime()+5000
    }
    fun close(){
        active=false
        worker.execute{session?.close();session=null;bitmap?.recycle();bitmap=null}
        worker.shutdown()
    }
}
