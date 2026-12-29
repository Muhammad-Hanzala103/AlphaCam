package app.alphacam.mobile

import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.util.concurrent.atomic.AtomicReference

internal data class Dial(val label:String,val min:Int,val max:Int,val initial:Int,val options:String?=null)

class StudioLink {
    companion object {
        internal val dials=listOf(
            Dial("Background",0,8,0,"Off|Portrait blur|Remove to green|Solid color|Photo|Looping video|Green screen|Blue screen|Luma key"),
            Dial("Portrait AI",0,1,0,"PC|Phone"),
            Dial("Face light",0,100,0),
            Dial("Blur radius",1,5,3),
            Dial("Backdrop",0,5,0,"Charcoal|White|Studio blue|Forest|Green|Black"),
            Dial("Key threshold",0,100,35),
            Dial("Edge softness",1,100,20),
            Dial("Key fill",0,3,0,"Solid color|Photo|Looping video|Blur"),
            Dial("Exposure",-60,60,0),
            Dial("Contrast",50,160,100),
            Dial("Saturation",0,175,100),
            Dial("Warmth",-40,40,0),
            Dial("Sharpen",0,100,0),
            Dial("Zoom",100,200,100),
            Dial("Mirror",0,1,0),
            Dial("Scroll speed",-50,50,0),
            Dial("Render delay ms",0,200,0),
            Dial("Photo overlay %",0,100,0),
            Dial("Hue degrees",-180,180,0),
            Dial("Tone curve",0,4,0,"Neutral|Soft film|High contrast|Lift shadows|Custom LUT"),
            Dial("Gain dB",-24,24,0),
            Dial("Noise gate dB",-80,-10,-80),
            Dial("Expander dB",-80,-10,-80),
            Dial("Compressor dB",-48,0,0),
            Dial("Ratio",1,12,4),
            Dial("Limiter dB",-24,0,0),
            Dial("Attack ms",1,80,5),
            Dial("Release ms",5,600,80),
            Dial("High pass Hz",0,250,0),
            Dial("Bass dB",-12,12,0),
            Dial("Mid dB",-12,12,0),
            Dial("Treble dB",-12,12,0),
            Dial("De esser %",0,100,0),
            Dial("Invert polarity",0,1,0),
            Dial("Noise suppression",0,1,0),
            Dial("Recording mode",0,3,0,"Video with mic|Video only|Microphone WAV|Video plus separate WAV"),
            Dial("Video Mbps",2,60,16),
            Dial("Recording FPS",0,2,0,"Match camera|30 FPS|60 FPS"),
            Dial("Audio kbps",0,3,3,"128|192|256|320"),
            Dial("Container",0,1,0,"MKV|MP4"),
            Dial("Video encoder",0,2,0,"Software AVC|NVIDIA AVC|Intel AVC"),
            Dial("Audio offset ms",0,500,0),
            Dial("Pan horizontal",-100,100,0),
            Dial("Pan vertical",-100,100,0),
            Dial("Custom key",0,4,0,"Use selected key|Red|Yellow|Cyan|Magenta"),
            Dial("Letterbox",0,3,0,"Original|Square|Cinema|4 by 3"),
            Dial("Photo mask",0,2,0,"Off|Luma mask|Inverted mask"),
            Dial("Gamma %",50,180,100),
            Dial("Phone look",0,8,0,"Off|Mono|Negative|Solarize|Sepia|Posterize|Whiteboard|Blackboard|Aqua"),
            Dial("Phone EV steps",-6,6,0),
        )
        val voices=listOf("Original","Podcast","Clear calls","Warm studio")
    }
    @Volatile var values:IntArray?=null
    @Volatile var recording=0
    private val pending=linkedMapOf<Int,Int>()
    val mask=AtomicReference<ByteArray?>()
    @Synchronized fun update(index:Int,value:Int){
        if(values!=null)pending[index]=value
    }
    fun receive(input:DataInputStream,status:Int){
        val incoming=IntArray(dials.size){i->
            val v=input.readInt()
            if(v !in dials[i].min..dials[i].max)throw IOException("Invalid filter setting")
            v
        }
        recording=status
        values=incoming
    }
    fun send(out:DataOutputStream){
        val changes=synchronized(this){
            if(pending.isEmpty())null else pending.toMap().also{pending.clear()}
        }
        changes?.forEach{(i,v)->out.writeByte(2);out.writeInt(i);out.writeInt(v)}
        val m=mask.getAndSet(null)
        if(m!=null){out.writeByte(3);out.write(m)}
        if(changes!=null || m!=null)out.flush()
    }
}
