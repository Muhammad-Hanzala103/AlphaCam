#![no_std]
use core::ffi::c_void;
#[panic_handler]
fn panic(_: &core::panic::PanicInfo) -> ! { loop {core::hint::spin_loop()} }

// ARM EABI links an unwind reference from compiler builtins even with panic=abort.
// No Rust exceptions cross this JNI boundary. Continue searching outside this frame.
#[cfg(target_arch="arm")]
#[no_mangle]
pub extern "C" fn rust_eh_personality() -> i32 { 8 }

// JNI primitive arguments only. No camera buffer crosses into the UI.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_target(
    _: *mut c_void, _: *mut c_void, height:i32, usb:i32, thermal:i32, congested:i32, requested:i32, fps:i32
) -> i32 {
    let automatic=match (height,fps,usb!=0) {
        (1080,60,true)=>28_000_000, (1080,60,false)=>24_000_000,
        (1080,_,_)=>16_000_000, (_,60,_)=>12_000_000,
        _=>8_000_000,
    };
    let base=if (2..=40).contains(&requested) {requested*1_000_000} else {automatic};
    if thermal>=3 || (congested!=0 && requested==0) {base*2/3} else {base}
}
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_tenths(
    _: *mut c_void, _: *mut c_void, frames:i32, millis:i64
) -> i32 {
    if frames<=0 || millis<=0 {return 0}
    ((frames as i64 *10000 + millis/2)/millis).min(1200) as i32
}
// Avoid a backlog of masks when camera or CPU load rises.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_portraitInterval(
    _: *mut c_void, _: *mut c_void, cost:i64, thermal:i32
)->i64 {
    (cost.clamp(0,500)*2).clamp(if thermal>=3 {250} else {75},500)
}
// UX states are shared with the on device controls.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_state(
    _: *mut c_void, _: *mut c_void, live:i32, paused:i32, scan:i32, paired:i32
) -> i32 {
    if scan!=0 {4} else if live!=0 {3} else if paused!=0 {2} else if paired!=0 {1} else {0}
}
