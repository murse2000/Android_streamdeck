package dev.flow.deck

import android.media.*
import java.util.concurrent.ArrayBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

class DeckAudio {
    private val buffer=ArrayBlockingQueue<ByteArray>(5)
    @Volatile private var enabled=false
    @Volatile private var generation=0
    fun accept(bytes:ByteArray){
        if(enabled&&!buffer.offer(bytes)){buffer.poll();buffer.offer(bytes)}
    }
    fun stop(){enabled=false;generation++;buffer.clear()}
    fun start(){
        stop()
        val version=generation
        enabled=true
        thread(name="Deck audio",isDaemon=true){
            runCatching{
                val track=AudioTrack.Builder().setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).build())
                    .setAudioFormat(AudioFormat.Builder().setSampleRate(24000).setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                        .setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
                    .setBufferSizeInBytes(maxOf(4800,AudioTrack.getMinBufferSize(24000,AudioFormat.CHANNEL_OUT_MONO,AudioFormat.ENCODING_PCM_16BIT))).build()
                try{
                    track.play()
                    while(enabled&&version==generation){
                        val packet=buffer.poll(100,TimeUnit.MILLISECONDS)?:continue
                        if(enabled&&version==generation)track.write(packet,4,packet.size-4)
                    }
                }finally{track.release()}
            }
        }
    }
}
