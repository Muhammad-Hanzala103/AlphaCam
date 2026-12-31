package app.alphacam.mobile

internal class SliderGuide(private val pattern:String,val hint:String){
    fun format(value:Int):String=if(value == -80 && pattern=="# dB")"Off" else pattern.replace("#",value.toString())
    companion object {
        fun read(lines:List<String>)=lines.filter{it.isNotBlank()}.associate{line->
            val parts=line.split('|',limit=3)
            parts[0].toInt() to SliderGuide(parts[1],parts[2])
        }
    }
}
