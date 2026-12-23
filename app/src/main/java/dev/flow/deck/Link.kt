package dev.flow.deck

import android.os.Handler
import android.os.Looper
import androidx.compose.runtime.*
import okhttp3.*
import org.json.*
import java.net.URI
import java.security.MessageDigest
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.TimeUnit
import javax.net.ssl.*

data class Quota(val period:String, val left:Int?, val reset:Long?)
data class Service(val name:String,val quotas:List<Quota>)

fun services(list:JSONArray):List<Service> = (0 until minOf(12,list.length())).mapNotNull { i ->
    val s=list.optJSONObject(i) ?: return@mapNotNull null
    val q=s.optJSONArray("limits") ?: return@mapNotNull null
    val limits=buildList<Quota> {
        for (j in 0 until minOf(3,q.length())) {
            val v=q.optJSONObject(j) ?: continue
            val p=v.optString("period")
            if(p in listOf("5H","W","M") && none { it.period==p })
                add(Quota(p,v.optInt("remaining",-1).takeIf { it in 0..100 },v.optLong("resetAt").takeIf { it>0 }))
        }
    }
    Service(s.optString("name").take(24),limits).takeIf { limits.isNotEmpty() && it.name.isNotBlank() }
}

data class Endpoint(val address:String="",val pin:String="",val token:String="") {
    fun valid()=address.matches(Regex("[a-zA-Z0-9.-]+:[0-9]{1,5}")) &&
        address.substringAfter(':').toInt() in 1..65535 && pin.matches(Regex("[a-f0-9]{64}")) &&
        token.matches(Regex("[A-Za-z0-9_-]{16,128}")) &&
        runCatching { Request.Builder().url("wss://$address/deck").build() }.isSuccess
}

// PC가 만든 QR(flowdeck://connect?v=1&address=...&pin=...&token=...)을 연결 정보로 바꾼다.
fun parseQrPayload(text:String?):Endpoint? {
    if(text.isNullOrBlank()) return null
    val uri=runCatching{URI(text.trim())}.getOrNull()?:return null
    if(!uri.scheme.equals("flowdeck",true) || !uri.host.equals("connect",true)) return null
    val params=(uri.rawQuery.orEmpty()).split('&').mapNotNull { part ->
        val i=part.indexOf('=')
        if(i<=0) null else part.substring(0,i) to part.substring(i+1)
    }.toMap()
    if(params["v"]!="1") return null
    val endpoint=Endpoint(params["address"].orEmpty(),params["pin"].orEmpty(),params["token"].orEmpty())
    return endpoint.takeIf { it.valid() }
}

// The fingerprint comes from the PC display, never from the network.
internal fun authenticationFailed(error:Throwable, code:Int?):Boolean =
    code==401 || code==403 || generateSequence(error){it.cause}.take(12).any {
        it is CertificateException || it is SSLPeerUnverifiedException
    }

private class Pinned(val pin:String):X509TrustManager {
    override fun getAcceptedIssuers()=emptyArray<X509Certificate>()
    override fun checkClientTrusted(chain:Array<X509Certificate>,type:String):Unit=throw CertificateException()
    override fun checkServerTrusted(chain:Array<X509Certificate>,type:String) {
        val cert=chain.firstOrNull() ?: throw CertificateException()
        cert.checkValidity()
        val digest=MessageDigest.getInstance("SHA-256").digest(cert.encoded).joinToString(""){"%02x".format(it)}
        if(digest!=pin) throw CertificateException("certificate mismatch")
    }
}

class Link(val notice:(String)->Unit) {
    var brightness by mutableFloatStateOf(-1f)
    val live=mutableStateMapOf<String,JSONObject>()
    var board by mutableStateOf<Board?>(null)
    var speakerPeak by mutableIntStateOf(-1)
    var micPeak by mutableIntStateOf(-1)
    var battery by mutableStateOf("")
    var panel by mutableStateOf(JSONObject())
    var state by mutableStateOf(JSONObject())
    var offer by mutableStateOf<LayoutOffer?>(null)
    var status by mutableStateOf("체험 모드")
    var online by mutableStateOf(false)
    var volume by mutableIntStateOf(65)
    var muted by mutableStateOf(true)
    var playing by mutableStateOf(false)
    var focus by mutableStateOf(false)
    var usage by mutableStateOf(emptyList<Service>())
    private val main=Handler(Looper.getMainLooper())
    val playback=DeckAudio()
    val players=java.util.concurrent.ConcurrentHashMap<String,AvcPlayer>()
    @Volatile private var socket:WebSocket?=null
    private val instance=java.util.UUID.randomUUID().toString()
    private var id=0L
    private val pending=mutableMapOf<Long,(Boolean)->Unit>()
    private fun cancelPending(){
        val callbacks=pending.values.toList()
        pending.clear()
        callbacks.forEach { it(false) }
    }
    private var delay=1000L
    private var client:OkHttpClient?=null

    fun previewFrame(jpeg:String){
        val ws=socket?:return
        if(online && state.optBoolean("preview") && jpeg.length<480000 && ws.queueSize()==0L)
            ws.send(JSONObject().put("type","preview").put("jpeg",jpeg).toString())
    }
    fun stop() {
        main.removeCallbacksAndMessages(null)
        cancelPending();playback.stop()
        socket?.cancel()
        socket=null
        offer=null
        client?.connectionPool?.evictAll()
        client=null
        online=false
    }
    fun start(e:Endpoint) {
        stop()
        speakerPeak=-1;micPeak=-1
        live.clear();board=null
        state=JSONObject()
        usage=emptyList()
        if(!e.valid()) { status="체험 모드";return }
        val trust=Pinned(e.pin)
        val ssl=SSLContext.getInstance("TLS").apply { init(null,arrayOf(trust),null) }
        client=OkHttpClient.Builder().sslSocketFactory(ssl.socketFactory,trust)
            .hostnameVerifier { _,session ->
                runCatching { trust.checkServerTrusted(arrayOf(session.peerCertificates[0] as X509Certificate),"TLS") }.isSuccess
            }.followRedirects(false).pingInterval(15,TimeUnit.SECONDS).build()
        delay=1000
        connect(e)
    }
    private fun connect(e:Endpoint,usb:Boolean=false) {
        status="연결 중"
        val address=if(usb)"127.0.0.1:"+e.address.substringAfter(':') else e.address
        val req=Request.Builder().url("wss://$address/deck").header("Authorization","Bearer ${e.token}").build()
        val listener=object:WebSocketListener(){
            override fun onOpen(ws:WebSocket,response:Response) {
                ws.send("""{"v":1,"type":"hello","client":"android","instance":"$instance","studio":1,"audio":1,"v2":1,"avc":1}""")
            }
            var lastAck=0L
            override fun onMessage(ws:WebSocket,bytes:okio.ByteString){
                if(socket!==ws)return
                if(bytes.size in 6..65536&&bytes.rangeEquals(0,byteArrayOf(83,78,68,33),0,4)){playback.accept(bytes.toByteArray());return}
                if(bytes.size !in 45..2097192)return
                val data=bytes.toByteArray()
                val key=String(data,0,32,Charsets.US_ASCII)
                players[key]?.frame(data)
                val now=android.os.SystemClock.elapsedRealtime()
                if(now-lastAck>900){
                    lastAck=now
                    val tick=java.nio.ByteBuffer.wrap(data,32,8).order(java.nio.ByteOrder.LITTLE_ENDIAN).long
                    main.post{if(socket===ws&&online)send("videoAck",tick.toString()){}}
                }
            }
            override fun onMessage(ws:WebSocket,text:String)  {
                if(text.length>18000000) { ws.cancel();return }
                main.post {
                    if(ws!==socket) return@post
                    runCatching {
                        val m=JSONObject(text)
                        require(m.getInt("v")==1)
                        when(m.getString("type")){
                            "panel" -> panel=m
                            "peaks" -> { speakerPeak=m.optInt("speaker",-1);micPeak=m.optInt("mic",-1) }
                            "board" -> { val next=parseBoard(m);if(board?.id!=next.id)live.clear();board=next }
                            "live" -> if(board?.id==m.optString("page")) live[m.getString("id")]=m
                            "state" -> {
                                if(m.optBoolean("studio")) state=m
                                volume=m.getInt("volume").coerceIn(0,100)
                                muted=m.getBoolean("micMuted")
                                playing=m.getBoolean("playing")
                                focus=m.getBoolean("focus")
                                m.optJSONArray("usage")?.let { usage=services(it) }
                                online=true
                                status=if(usb)"PC 연결됨 · USB" else "PC 연결됨"
                                val probe=m.optLong("probe")
                                if(probe>0)send("echo",probe.toString()){}
                                delay=1000
                            }
                            "layout.offer" -> if(online && offer==null) {
                                runCatching { parseOffer(m) }.onSuccess { offer=it }
                                    .onFailure { notice("PC 배치 형식을 확인하세요") }
                            }
                            "ack" -> {
                                val ok=m.getBoolean("ok")
                                pending.remove(m.getLong("id"))?.invoke(ok)
                                if(!ok) notice(m.optString("error","실행 실패").take(100))
                                else m.optString("result").takeIf{it.isNotBlank()}?.let{notice(it.take(180))}
                            }
                        }
                    }.onFailure { status="응답 오류";ws.cancel() }
                }
            }
            override fun onClosing(ws:WebSocket,code:Int,reason:String) { ws.close(1000,null) }
            override fun onClosed(ws:WebSocket,code:Int,reason:String)=lost(ws,false)
            override fun onFailure(ws:WebSocket,t:Throwable,response:Response?)=lost(ws,
                authenticationFailed(t,response?.code))
            fun lost(ws:WebSocket,auth:Boolean) {
                main.post {
                    if(socket!==ws) return@post
                    online=false;playback.stop();live.clear()
                    cancelPending()
                    offer=null
                    socket=null
                    usage=emptyList()
                    status=if(auth) "인증 확인" else "재연결 중"
                    if(!auth){
                        val fallback=!usb&&!e.address.startsWith("127.0.0.1:")
                        main.postDelayed({connect(e,fallback)},if(fallback)250L else delay)
                        if(!fallback)delay=(delay*2).coerceAtMost(5000)
                    }
                }
            }
        }
        val ws=client!!.newWebSocket(req,listener)
        socket=ws
        main.postDelayed({if(ws===socket && !online) ws.cancel()},if(usb)2500 else 6000)
    }
    fun publish(profile:Int,tiles:List<Tile>) {
        if(online && board==null) socket?.send(JSONObject().put("v",1).put("type","layout")
            .put("profile",profile).put("tiles",JSONArray(tiles.map{it.json()})).toString())
    }
    fun send(action:String,value:String,result:(Boolean)->Unit) {
        val m=JSONObject().put("v",1).put("type","action").put("id",++id)
            .put("action",action).put("value",value)
        if(!online || socket?.send(m.toString())!=true) {
            result(false)
            notice("PC 연결을 확인하세요")
            return
        }
        val request=id
        pending[request]=result
        main.postDelayed({ pending.remove(request)?.invoke(false) },if(action in listOf("run","double","hold","project","panel","pick")) 150000L else 4000L)
    }
}
