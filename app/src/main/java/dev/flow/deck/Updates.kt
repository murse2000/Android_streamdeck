package dev.flow.deck

import android.content.Intent
import android.content.SharedPreferences
import android.net.Uri
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.*
import kotlinx.coroutines.*
import okhttp3.*
import org.json.JSONObject
import java.util.concurrent.TimeUnit

private const val repo="murse2000/Android_streamdeck"
private val client=OkHttpClient.Builder().callTimeout(12,TimeUnit.SECONDS).build()

class Updates(val current:String,private val pref:SharedPreferences){
    var available by mutableStateOf(pref.getString("latest",null)?.takeIf { newer(it,current) })
    var busy by mutableStateOf(false)
    var failed by mutableStateOf(false)
    suspend fun check(force:Boolean=false){
        val age=System.currentTimeMillis()-pref.getLong("checkedAt",0)
        if(busy || (!force && age in 0L until 86400000L)) return
        busy=true
        try {
            val tag=withContext(Dispatchers.IO){
                val request=Request.Builder().url("https://api.github.com/repos/$repo/releases/latest")
                    .header("User-Agent","FlowDeck-Android/$current").build()
                client.newCall(request).execute().use {
                    check(it.isSuccessful)
                    val release=JSONObject(it.body!!.string())
                    val name=release.getString("tag_name")
                    require(Regex("v[0-9]+[.][0-9]+[.][0-9]+").matches(name))
                    val assets=release.getJSONArray("assets")
                    require((0 until assets.length()).any { i-> assets.getJSONObject(i).getString("name").endsWith(".apk") })
                    name
                }
            }
            pref.edit().putString("latest",tag).putLong("checkedAt",System.currentTimeMillis()).apply()
            available=tag.takeIf { newer(it,current) }
            failed=false
        }catch(e:CancellationException){throw e}
        catch(e:Exception){failed=true}
        finally {busy=false}
    }
}

@Composable fun UpdateRow(updates:Updates){
    val scope=rememberCoroutineScope()
    val context=LocalContext.current
    Row(verticalAlignment=Alignment.CenterVertically){
        Text("Flow Deck v${updates.current}",Modifier.weight(1f))
        TextButton({scope.launch { updates.check(true) }},enabled=!updates.busy){
            Text(if(updates.busy)"확인 중…" else "업데이트 확인")
        }
    }
    if(updates.failed) Text("GitHub에 연결할 수 없습니다. 잠시 후 다시 확인하세요.",fontSize=14.sp)
    else if(!updates.busy && updates.available==null) Text("설치할 새 버전이 없습니다.",fontSize=14.sp)
    updates.available?.let { tag ->
        Text("$tag 사용 가능 · 릴리스의 APK 파일을 내려받아 열고 업데이트를 선택하세요.",fontSize=14.sp)
        Button({
            val intent=Intent(Intent.ACTION_VIEW,Uri.parse("https://github.com/$repo/releases/tag/$tag"))
            runCatching {context.startActivity(intent)}.onFailure {
                android.widget.Toast.makeText(context,"브라우저를 확인하세요",android.widget.Toast.LENGTH_SHORT).show()
            }
        }){Text("GitHub에서 $tag 열기")}
    }
}
