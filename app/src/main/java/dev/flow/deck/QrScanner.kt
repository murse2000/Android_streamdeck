package dev.flow.deck

import android.Manifest
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.ImageProxy
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalLifecycleOwner
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import com.google.mlkit.vision.barcode.BarcodeScannerOptions
import com.google.mlkit.vision.barcode.BarcodeScanning
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.common.InputImage
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

/**
 * PC 화면의 Flow Deck QR을 카메라로 촬영해 연결 정보를 읽는다.
 * Google Play 서비스 없이 CameraX와 번들 ML Kit 모델만 사용한다.
 */
@Composable
@androidx.annotation.OptIn(androidx.camera.core.ExperimentalGetImage::class)
fun QrScannerScreen(onClose:()->Unit,onScanned:(String)->Unit){
    val context=LocalContext.current
    val lifecycleOwner=LocalLifecycleOwner.current
    var granted by remember {
        mutableStateOf(ContextCompat.checkSelfPermission(context,Manifest.permission.CAMERA)==PackageManager.PERMISSION_GRANTED)
    }
    var denied by remember { mutableStateOf(false) }
    val permission=rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()){ ok ->
        granted=ok
        denied=!ok
    }
    LaunchedEffect(Unit){ if(!granted) permission.launch(Manifest.permission.CAMERA) }
    BackHandler{ onClose() }

    val previewView=remember { PreviewView(context) }
    val handled=remember { AtomicBoolean(false) }
    DisposableEffect(granted,lifecycleOwner){
        if(!granted){
            onDispose { }
        } else {
            val executor=Executors.newSingleThreadExecutor()
            val scanner=BarcodeScanning.getClient(
                BarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build())
            val main=Handler(Looper.getMainLooper())
            val future=ProcessCameraProvider.getInstance(context)
            val listener=Runnable {
                try{
                    val provider=future.get()
                    val preview=Preview.Builder().build().also { it.setSurfaceProvider(previewView.surfaceProvider) }
                    val analysis=ImageAnalysis.Builder()
                        .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                        .build()
                    analysis.setAnalyzer(executor){ image:ImageProxy ->
                        val media=image.image
                        if(handled.get() || media==null){ image.close(); return@setAnalyzer }
                        val input=InputImage.fromMediaImage(media,image.imageInfo.rotationDegrees)
                        scanner.process(input)
                            .addOnSuccessListener { codes ->
                                val raw=codes.firstNotNullOfOrNull { it.rawValue }
                                if(raw!=null && handled.compareAndSet(false,true)){
                                    main.post { onScanned(raw) }
                                }
                            }
                            .addOnCompleteListener { image.close() }
                    }
                    provider.unbindAll()
                    provider.bindToLifecycle(lifecycleOwner,CameraSelector.DEFAULT_BACK_CAMERA,preview,analysis)
                }catch(e:Exception){
                    main.post { denied=true }
                }
            }
            future.addListener(listener,ContextCompat.getMainExecutor(context))
            onDispose {
                try{ future.get().unbindAll() }catch(_:Exception){ }
                try{ scanner.close() }catch(_:Exception){ }
                executor.shutdown()
            }
        }
    }

    Box(Modifier.fillMaxSize().background(Color.Black)){
        if(granted){
            AndroidView(factory={previewView},modifier=Modifier.fillMaxSize())
            Box(Modifier.align(Alignment.Center).size(250.dp).glass(),contentAlignment=Alignment.Center){
                Text("PC 화면의 QR을 사각형 안에 맞춰 주세요",color=ink,fontSize=15.sp,fontWeight=FontWeight.Medium)
            }
        } else {
            Column(Modifier.align(Alignment.Center),horizontalAlignment=Alignment.CenterHorizontally,
                verticalArrangement=Arrangement.spacedBy(12.dp)){
                Text(if(denied) "카메라 권한이 필요합니다. 설정에서 허용해 주세요." else "카메라 권한을 요청하는 중입니다.",
                    color=Color.White,fontSize=16.sp)
                if(denied){
                    Button({ permission.launch(Manifest.permission.CAMERA) }){ Text("카메라 권한 허용") }
                }
            }
        }
        Row(Modifier.align(Alignment.TopStart).padding(16.dp),verticalAlignment=Alignment.CenterVertically){
            IconButton(onClick={ onClose() },modifier=Modifier.size(48.dp).glass()){
                Icon(Icons.Rounded.Close,"닫기",tint=ink)
            }
            Spacer(Modifier.width(12.dp))
            Text("PC 화면의 Flow Deck QR 촬영",color=ink,fontSize=18.sp,fontWeight=FontWeight.Bold,
                modifier=Modifier.glass().padding(horizontal=14.dp,vertical=8.dp))
        }
        Text("QR을 찍으면 주소·지문·토큰이 자동 저장되고 바로 연결됩니다.",color=ink,fontSize=14.sp,
            modifier=Modifier.align(Alignment.BottomCenter).padding(18.dp).glass().padding(horizontal=14.dp,vertical=8.dp))
    }
}
