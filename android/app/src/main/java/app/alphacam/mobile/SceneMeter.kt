package app.alphacam.mobile

import android.graphics.Bitmap
import android.os.SystemClock
import android.view.TextureView
import kotlin.math.abs

/** Sparse, reusable preview probe. The main thread never reads a full resolution frame. */
internal class SceneMeter {
    private val bitmap=Bitmap.createBitmap(32,18,Bitmap.Config.ARGB_8888)
    private val colors=IntArray(576)
    private val last=IntArray(576)
    private var next=0L
    private var stamp=0L
    private var mean=0
    fun read(view:TextureView,link:Capture.Link){
        val now=SystemClock.elapsedRealtime()
        val current=view.surfaceTexture?.timestamp?:return
        if(!link.ready || !link.hasPreview || !view.isAvailable || now<next || current==stamp)return
        next=now+360
        stamp=current
        try {if(view.getBitmap(bitmap)!==bitmap)return} catch(_:RuntimeException){return}
        bitmap.getPixels(colors,0,32,0,0,32,18)
        var total=0
        var hot=0
        var center=0
        for(i in colors.indices){
            val p=colors[i]
            val y=(54*(p shr 16 and 255)+183*(p shr 8 and 255)+19*(p and 255)) shr 8
            colors[i]=y
            total+=y
            if(i%32 in 8..23 && i/32 in 4..13)center+=y
            if(y>238)hot++
        }
        val avg=total/colors.size
        val change=avg-mean
        var movement=0
        for(i in colors.indices){
            if(abs(colors[i]-last[i]-change)>12)movement++
            last[i]=colors[i]
        }
        mean=avg
        // Give the subject extra weight without ignoring bright edges.
        link.meter((avg+center/160)/2,hot*100/colors.size,(movement*250/colors.size).coerceAtMost(100))
    }
}
