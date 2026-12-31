package app.alphacam.mobile

import android.content.SharedPreferences
import java.io.*
import java.lang.reflect.Proxy
import org.junit.Test

class StudioLinkTest {
    private val data=mutableMapOf<Any,Any>()
    private val prefs=Proxy.newProxyInstance(javaClass.classLoader,
        arrayOf(SharedPreferences::class.java,SharedPreferences.Editor::class.java)){ proxy,method,args ->
        when(method.name){
            "getInt","getBoolean" -> data[args[0]]?:args[1]
            "putInt","putBoolean" -> {data[args[0]]=args[1];proxy}
            "remove" -> {data.remove(args[0]);proxy}
            "edit" -> proxy
            "apply" -> null
            else -> error(method.name)
        }
    } as SharedPreferences
    private val pc=StudioLink.dials.map{it.initial}.toIntArray()
    private fun exchange(phone:StudioLink):ByteArray{
        val input=ByteArrayOutputStream()
        pc.forEach{DataOutputStream(input).writeInt(it)}
        phone.receive(DataInputStream(input.toByteArray().inputStream()),0,8,pc.size)
        return ByteArrayOutputStream().apply{phone.send(DataOutputStream(this))}.toByteArray()
    }
    @Test fun allSlidersHaveNamesHintsAndFormattedRanges(){
        val guides=SliderGuide.read(java.io.File("src/main/assets/sliders.txt").readLines())
        val sliders=StudioLink.dials.indices.filter{
            val d=StudioLink.dials[it]
            d.options==null && d.max-d.min>1
        }
        check(sliders.toSet()==guides.keys)
        for(i in sliders){
            val d=StudioLink.dials[i]
            val guide=guides.getValue(i)
            check(d.label.isNotBlank() && guide.hint.length>15)
            check(guide.format(d.min)!=guide.format(d.max))
        }
        check(guides.getValue(13).format(125)=="125%")
        check(guides.getValue(20).format(-6)=="-6 dB")
        check(guides.getValue(21).format(-80)=="Off")
        check(guides.getValue(49).format(-3)=="-3")
    }
    @Test fun offlineEditsAndLiveChanges(){
        val idle=StudioLink(prefs,true)
        idle.update(51,2)
        idle.update(-2,1)
        pc[49]=2
        val live=StudioLink(prefs,false)
        val changes=exchange(live)
        check(changes.size==9 && live.values!![49]==2)
        DataInputStream(changes.inputStream()).use{
            check(it.readByte().toInt()==2 && it.readInt()==51 && it.readInt()==2)
        }
        check(exchange(live).isEmpty() && live.values!![51]==2)
        pc[51]=2
        check(exchange(live).isEmpty())
        pc[51]=1
        check(exchange(live).isEmpty() && live.values!![51]==1)
        check(exchange(StudioLink(prefs,false)).isEmpty())
    }
    @Test fun conflictSettlesWithoutBlockingLaterPcChanges(){
        var ms=100L
        val live=StudioLink(prefs,false).apply{nowMs={ms}}
        exchange(live)
        live.update(49,2)
        check(exchange(live).size==9)
        pc[49]=3
        exchange(live)
        check(live.values!![49]==2)
        ms+=1300
        exchange(live)
        check(live.values!![49]==3)
        pc[49]=1
        exchange(live)
        check(live.values!![49]==1)
        check(exchange(StudioLink(prefs,false)).isEmpty())
    }
    @Test fun repeatedResetDoesNotFloodReceiver(){
        val live=StudioLink(prefs,false)
        exchange(live)
        repeat(6){live.update(-3,0);check(exchange(live).isEmpty())}
    }
    @Test fun fullFrameKeepsFocusAndVoice(){
        val phone=StudioLink(prefs,true)
        for(mode in StudioLink.scenes.indices){
            phone.update(-4,mode)
            check(phone.values!![13]==100 && phone.values!![56]==0)
        }
        phone.update(20,3)
        phone.update(51,2)
        phone.update(13,150)
        phone.update(56,2)
        phone.update(-5,0)
        check(phone.values!![13]==100 && phone.values!![56]==0 && phone.values!![51]==2)
        phone.update(-3,0)
        check(phone.values!![51]==1 && phone.values!![20]==3)
    }
}
