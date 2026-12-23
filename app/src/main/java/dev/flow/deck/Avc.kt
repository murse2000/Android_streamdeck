package dev.flow.deck

import android.graphics.SurfaceTexture
import android.media.*
import android.os.*
import android.view.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.foundation.gestures.*
import androidx.compose.ui.input.pointer.*
import androidx.compose.ui.unit.dp
import androidx.compose.ui.geometry.Offset
import java.util.concurrent.atomic.AtomicInteger

class AvcPlayer(private val link:Link,private val id:String,val w:Int,val h:Int):TextureView.SurfaceTextureListener {
    private val thread=HandlerThread("Deck AVC").apply{start()}
    private val handler=Handler(thread.looper)
    private var output:Surface?=null
    private var codec:MediaCodec?=null
    private val count=AtomicInteger()
    private var frames=0
    private var start=0L
    private var failed=false
    override fun onSurfaceTextureAvailable(texture:SurfaceTexture,width:Int,height:Int){
        val surface=Surface(texture)
        handler.post{output=surface}
        link.players[id]=this
    }
    override fun onSurfaceTextureSizeChanged(t:SurfaceTexture,w:Int,h:Int){}
    override fun onSurfaceTextureUpdated(t:SurfaceTexture){}
    override fun onSurfaceTextureDestroyed(t:SurfaceTexture):Boolean{
        link.players.remove(id,this);handler.post{release();t.release()};return false
    }
    private fun release(){runCatching{codec?.release()};codec=null;output?.release();output=null}
    fun close(){link.players.remove(id,this);handler.post{release()};thread.quitSafely()}
    fun frame(bytes:ByteArray){
        if(count.incrementAndGet()>5){count.decrementAndGet();return}
        handler.post{
            try{
                val surface=output?:return@post
                if(failed)return@post
                if(codec==null){
                    // Join on an access unit with in-band SPS/PPS.
                    if((42 until bytes.size-1).none{bytes[it].toInt()==1&&bytes[it-1].toInt()==0&&bytes[it-2].toInt()==0&&(bytes[it+1].toInt() and 31)==7})return@post
                    val c=MediaCodec.createDecoderByType("video/avc")
                    codec=c
                    val format=MediaFormat.createVideoFormat("video/avc",w,h)
                    format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE,2097152)
                    c.configure(format,surface,null,0);c.start()
                    android.util.Log.i("FlowVideo","decoder="+c.name+" "+w+"x"+h)
                    start=SystemClock.elapsedRealtime()
                }
                val c=codec?:return@post
                val info=MediaCodec.BufferInfo()
                fun drain(){
                    while(true){
                        val out=c.dequeueOutputBuffer(info,0)
                        if(out==MediaCodec.INFO_TRY_AGAIN_LATER)break
                        if(out>=0){c.releaseOutputBuffer(out,true);frames++}
                    }
                }
                drain()
                val i=c.dequeueInputBuffer(10000)
                if(i>=0){
                    c.getInputBuffer(i)!!.apply{clear();put(bytes,40,bytes.size-40)}
                    c.queueInputBuffer(i,0,bytes.size-40,System.nanoTime()/1000,0)
                }
                drain()
                val elapsed=SystemClock.elapsedRealtime()-start
                if(elapsed>3000){
                    if(frames==0)error("decoder stalled")
                    android.util.Log.i("FlowVideo","decoded fps="+frames*1000/elapsed)
                    frames=0;start=SystemClock.elapsedRealtime()
                }
            }catch(e:Exception){failed=true;release();Handler(Looper.getMainLooper()).post{link.send("videoFail",id){}}}
            finally{count.decrementAndGet()}
        }
    }
}
@Composable fun Movie(link:Link,id:String,w:Int,h:Int,modifier:Modifier){
    key(id,w,h){
        val player=remember{AvcPlayer(link,id,w,h)}
        DisposableEffect(player){onDispose{player.close()}}
        AndroidView(factory={TextureView(it).apply{surfaceTextureListener=player}},modifier=modifier)
    }
}
fun Modifier.mouseInput(link:Link,id:String,control:Boolean,right:Boolean,wheel:Boolean,full:()->Unit):Modifier{
    fun send(pos:Offset,size:androidx.compose.ui.unit.IntSize,op:String){
        val x=(pos.x/size.width*10000).toInt().coerceIn(0,10000)
        val y=(pos.y/size.height*10000).toInt().coerceIn(0,10000)
        link.send("pointer","$id,$x,$y,$op"){}
    }
    return pointerInput(id,control,right,wheel){
        detectTapGestures(onDoubleTap={full()},onTap={if(control&&!wheel)send(it,size,if(right)"right" else "left")})
    }.pointerInput(id,control,wheel){
        if(!control)return@pointerInput
        var dragging=false
        var dy=0f
        var last=0L
        fun end(){if(dragging)send(Offset.Zero,size,"up");dragging=false}
        try{
            detectDragGestures(onDragStart={dy=0f;if(!wheel){send(it,size,"down");dragging=true}},onDragEnd={end()},onDragCancel={end()}){c,d->
                c.consume();dy+=d.y
                val now=SystemClock.elapsedRealtime()
                if(wheel&&kotlin.math.abs(dy)>20.dp.toPx()){send(c.position,size,if(dy>0)"scrollUp" else "scrollDown");dy=0f}
                else if(!wheel&&now-last>30){send(c.position,size,"move");last=now}
            }
        }finally{end()}
    }
}
