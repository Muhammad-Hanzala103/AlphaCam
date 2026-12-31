package app.alphacam.mobile

import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.util.concurrent.atomic.AtomicReference

internal data class Dial(val label:String,val min:Int,val max:Int,val initial:Int,val options:String?=null)

class StudioLink internal constructor(private val prefs:android.content.SharedPreferences,val offline:Boolean) {
    @JvmOverloads constructor(context:android.content.Context,offline:Boolean=false):
        this(context.getSharedPreferences("camera_controls",0),offline)
    companion object {
        internal val dials=listOf(
            Dial("Background",0,8,0,"Off|Portrait blur|Remove to green|Solid color|Photo|Looping video|Green screen|Blue screen|Luma key"),
            Dial("Portrait AI",0,1,0,"PC|Phone"),
            Dial("Face light",0,100,0),
            Dial("Background blur",1,5,3),
            Dial("Backdrop",0,5,0,"Charcoal|White|Studio blue|Forest|Green|Black"),
            Dial("Key sensitivity",0,100,35),
            Dial("Edge softness",1,100,20),
            Dial("Key fill",0,3,0,"Solid color|Photo|Looping video|Blur"),
            Dial("Video exposure",-60,60,0),
            Dial("Contrast",50,160,100),
            Dial("Saturation",0,175,100),
            Dial("Warmth",-40,40,0),
            Dial("Sharpness",0,100,0),
            Dial("Zoom amount",100,200,100),
            Dial("Mirror",0,1,0),
            Dial("Scroll speed",-50,50,0),
            Dial("Video delay",0,200,0),
            Dial("Photo opacity",0,100,0),
            Dial("Hue",-180,180,0),
            Dial("Tone curve",0,4,0,"Neutral|Soft film|High contrast|Lift shadows|Custom LUT"),
            Dial("Microphone gain",-24,24,0),
            Dial("Noise gate",-80,-10,-80),
            Dial("Expander",-80,-10,-80),
            Dial("Compressor threshold",-48,0,0),
            Dial("Compression ratio",1,12,4),
            Dial("Limiter ceiling",-24,0,0),
            Dial("Attack time",1,80,5),
            Dial("Release time",5,600,80),
            Dial("Low cut",0,250,0),
            Dial("Bass",-12,12,0),
            Dial("Midrange",-12,12,0),
            Dial("Treble",-12,12,0),
            Dial("De esser",0,100,0),
            Dial("Invert polarity",0,1,0),
            Dial("Noise suppression",0,1,0),
            Dial("Recording mode",0,3,0,"Video with mic|Video only|Microphone WAV|Video plus separate WAV"),
            Dial("Recording bitrate",2,60,16),
            Dial("Recording FPS",0,2,0,"Match camera|30 FPS|60 FPS"),
            Dial("Audio kbps",0,3,3,"128|192|256|320"),
            Dial("Container",0,1,0,"MKV|MP4"),
            Dial("Video encoder",0,2,0,"Software AVC|NVIDIA AVC|Intel AVC"),
            Dial("Audio delay",0,500,0),
            Dial("Horizontal position",-100,100,0),
            Dial("Vertical position",-100,100,0),
            Dial("Custom key",0,4,0,"Use selected key|Red|Yellow|Cyan|Magenta"),
            Dial("Letterbox",0,3,0,"Original|Square|Cinema|4 by 3"),
            Dial("Photo mask",0,2,0,"Off|Luma mask|Inverted mask"),
            Dial("Gamma",50,180,100),
            Dial("Phone look",0,8,0,"Off|Mono|Negative|Solarize|Sepia|Posterize|Whiteboard|Blackboard|Aqua"),
            Dial("Camera exposure",-6,6,0),
            Dial("Auto lighting",0,1,1),
            Dial("Autofocus",0,2,1,"Lock focus|Continuous|Face and eyes"),
            Dial("WiFi bitrate limit",2,24,10),
            Dial("WiFi policy",0,1,0,"Motion adaptive|Save data"),
            Dial("Portrait detail",0,2,2,"Light|Balanced|Hair and hands"),
            Dial("Chair cleanup",0,100,0),
            Dial("Auto zoom",0,2,0,"Off|Center me|Close up"),
            Dial("Skin softness",0,100,0),
            Dial("Eye contact",0,100,0),
            Dial("Hand reactions",0,1,0),
            Dial("Eye line guide",0,1,0),
            Dial("Face style",0,3,0,"Original|Natural|Warm studio|Cool daylight"),
        )
        val scenes=listOf("Everyday call","Low light","Portrait studio","Shared WiFi","Reactions")
        private val voiceSettings=arrayOf(
            intArrayOf(0,-80,-80,0,4,0,5,80,0,0,0,0,0,0,0),
            intArrayOf(4,-56,-44,-18,3,-2,6,105,85,1,2,1,25,0,1),
            intArrayOf(6,-48,-39,-21,4,-3,3,70,110,-2,3,1,50,0,1),
            intArrayOf(3,-65,-54,-14,2,-1,10,140,60,3,0,2,20,0,0))
        val voices=listOf("Original","Podcast","Clear calls","Warm studio")
    }
    private val desired=linkedMapOf<Int,Int>()
    private val sent=mutableMapOf<Int,Long>()
    private val conflict=mutableMapOf<Int,Int>()
    private var nextBatch=0L
    internal var nowMs:()->Long={System.nanoTime()/1_000_000L}
    @Volatile var connected=false
    @Volatile var values:IntArray?=IntArray(dials.size){i->
        val d=dials[i]
        prefs.getInt("dial$i",d.initial).coerceIn(d.min,d.max).also{
            if(prefs.getBoolean("changed$i",false))desired[i]=it
        }
    }
    @Volatile var recording=0
    @Volatile var extended=false
    @Volatile var detectorWarning=false
    @Volatile private var reply=false
    val tracking=AtomicReference<IntArray?>()
    private val pending=linkedMapOf<Int,Int>()
    private val compressed by lazy {ByteArray(65536)}
    val mask=AtomicReference<ByteArray?>()
    // Store only explicit phone edits for replay. PC changes win on untouched controls.
    @Synchronized fun update(index:Int,value:Int){
        if(index==-2){
            if(connected && (value==0 || recording==1))pending[index]=value
            return
        }
        val v=values?.clone()?:return
        val changes=linkedMapOf<Int,Int>()
        fun set(i:Int,n:Int){
            if(i in dials.indices && n in dials[i].min..dials[i].max){
                if(!connected || v[i]!=n)changes[i]=n
                v[i]=n
            }
        }
        when(index){
            -1->voiceSettings.getOrNull(value)?.forEachIndexed{i,n->set(i+20,n)}
            -3->dials.indices.filter{it !in 20..41}.forEach{set(it,dials[it].initial)}
            -4->{
                for(i in listOf(0,1,2,3,13,42,43,49,50,51,52,53,54,55,56,57,58,59,60,61))set(i,dials[i].initial)
                when(value){
                    0->{set(51,2);set(61,1)}
                    1->{set(51,2);set(2,35);set(57,16);set(61,2)}
                    2->{set(0,1);set(1,1);set(51,2);set(55,25);set(57,24);set(61,1)}
                    3->{set(52,4);set(53,1);set(54,0)}
                    4->{set(51,2);set(59,1);set(61,1)}
                }
            }
            -5->for(i in listOf(13,42,43,56))set(i,dials[i].initial)
            else->set(index,value)
        }
        val save=prefs.edit()
        for((i,n) in changes){
            desired[i]=n;sent.remove(i);conflict.remove(i)
            save.putInt("dial$i",n).putBoolean("changed$i",true)
            if(connected && (extended || i<50))pending[i]=n
        }
        save.apply()
        values=v
    }
    fun receive(input:DataInputStream,status:Int,version:Int,count:Int){
        val n=if(version==8)count else 50
        if(n!=50 && n!=dials.size)throw IOException("Unsupported studio version")
        if(version==8 && n==50)reply=true
        extended=n==dials.size
        val incoming=IntArray(dials.size){i->
            val v=if(i<n)input.readInt() else dials[i].initial
            if(v !in dials[i].min..dials[i].max)throw IOException("Invalid filter setting")
            v
        }
        synchronized(this){
            recording=status
            if(version==8 && n==50)return
            connected=true
            val save=prefs.edit()
            for(i in 0 until n){
                val wanted=desired[i]
                if(wanted!=null && (wanted!=incoming[i] || pending.containsKey(i))){
                    if(i !in sent)pending[i]=wanted else conflict[i]=incoming[i]
                    incoming[i]=wanted
                }else if(wanted!=null){
                    desired.remove(i);sent.remove(i);pending.remove(i);conflict.remove(i)
                    save.remove("changed$i")
                }
                if(values?.get(i)!=incoming[i])save.putInt("dial$i",incoming[i])
            }
            save.apply()
            values=incoming
        }
    }
    fun send(out:DataOutputStream){
        if(reply){reply=false;out.writeByte(4);out.flush()}
        val points=tracking.getAndSet(null)
        if(extended && points!=null && points.size==20){
            out.writeByte(5)
            points.forEach{out.writeShort(it.coerceIn(0,10000))}
            out.flush()
        }
        val changes=synchronized(this){
            val now=nowMs()
            // A PC edit can supersede a phone echo before the writer sends it.
            // Accept its newest snapshot after allowing for in flight packets.
            if(conflict.isNotEmpty()){
                val expired=conflict.keys.filter{now-(sent[it]?:now)>=1200}
                if(expired.isNotEmpty()){
                    val v=values!!.clone()
                    val save=prefs.edit()
                    for(i in expired){
                        v[i]=conflict.remove(i)!!
                        sent.remove(i);desired.remove(i)
                        save.putInt("dial$i",v[i]).remove("changed$i")
                    }
                    save.apply();values=v
                }
            }
            if(pending.isEmpty() || now<nextBatch)null else {
                // Bound bursts to the receiver's 120 updates per second limit.
                val batch=pending.entries.take(20).associate{it.key to it.value}
                for(i in batch.keys){pending.remove(i);if(i>=0)sent[i]=now}
                nextBatch=now+batch.size*10L
                batch
            }
        }
        changes?.forEach{(i,v)->out.writeByte(2);out.writeInt(i);out.writeInt(v)}
        val m=mask.getAndSet(null)
        if(m!=null){
            if(extended){
                val zip=java.util.zip.Deflater(1)
                try{
                    zip.setInput(m);zip.finish()
                    val count=zip.deflate(compressed)
                    if(zip.finished() && count in 1..65535){
                        out.writeByte(6);out.writeShort(count);out.write(compressed,0,count)
                    }else{out.writeByte(3);out.write(m)}
                }finally{zip.end()}
            }else{out.writeByte(3);out.write(m)}
        }
        if(changes!=null || m!=null)out.flush()
    }
}
