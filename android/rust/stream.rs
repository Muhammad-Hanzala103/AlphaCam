#![cfg_attr(not(test),no_std)]
use core::ffi::c_void;
#[cfg(not(test))]
#[panic_handler]
fn panic(_: &core::panic::PanicInfo) -> ! { loop {core::hint::spin_loop()} }

// Some Android compiler builtins keep an unwind reference even with panic=abort.
// No exception can unwind across these JNI calls.
#[cfg(not(test))]
#[no_mangle]
pub extern "C" fn rust_eh_personality() -> i32 {
    if cfg!(target_arch="arm") {8} else {3}
}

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
    (cost.clamp(0,500)*2).clamp(if thermal>=3 {250} else {45},500)
}
// UX states are shared with the on device controls.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_state(
    _: *mut c_void, _: *mut c_void, live:i32, paused:i32, scan:i32, paired:i32
) -> i32 {
    if scan!=0 {4} else if live!=0 {3} else if paused!=0 {2} else if paired!=0 {1} else {0}
}
// Auto alone shares the link. Units are whole Mbps, stepped once per second.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_share(
    _: *mut c_void, _: *mut c_void, height:i32, fps:i32, motion:i32, limit:i32,
    saver:i32, busy:i32, previous:i32
)->i32 {
    let cap=limit.clamp(2,if saver!=0 {4}else{24});
    let floor=if saver!=0 || height==720 {2}else if fps==60 {5}else{3};
    let goal=(floor+motion.clamp(0,100)*(if saver!=0 {2}else if fps==60 {12}else{8})/100).min(cap);
    if busy!=0 {return (previous*3/4).clamp(2,cap)}
    if previous<2 {return goal}
    goal.clamp(previous-2,previous+1).min(cap)
}

// Positive means the scene is underexposed. Return only a small bias for AE.
#[no_mangle]
pub extern "system" fn Java_app_alphacam_mobile_StreamPolicy_light(
    _: *mut c_void, _: *mut c_void, level:i32, highlights:i32, bias:i32
)->i32 {
    if highlights>8 || level>110 {(bias-1).max(0)}
    else if level<77 && highlights<4 {(bias+1).min(3)}
    else {bias}
}

#[cfg(test)]
mod checks {
    use super::*;
    use core::ptr::null_mut;
    fn share(motion:i32,cap:i32,saver:i32,busy:i32,last:i32)->i32{
        Java_app_alphacam_mobile_StreamPolicy_share(null_mut(),null_mut(),1080,60,motion,cap,saver,busy,last)
    }
    #[test] fn conserve_wifi(){
        assert_eq!(share(0,10,1,0,0),2);
        assert_eq!(share(100,24,1,0,0),4);
        assert_eq!(share(100,10,0,0,12),10);
        assert_eq!(share(100,10,0,1,10),7);
        assert_eq!(share(100,10,0,0,7),8);
        assert_eq!(share(100,10,1,0,10),4);
        assert_eq!(share(100,10,1,1,2),2);
    }
    #[test] fn exposure_bounds(){
        let bias=|avg,hot,last|Java_app_alphacam_mobile_StreamPolicy_light(null_mut(),null_mut(),avg,hot,last);
        assert_eq!(bias(23,0,0),1);assert_eq!(bias(23,0,3),3);
        assert_eq!(bias(50,10,2),1);assert_eq!(bias(128,0,0),0);
        assert_eq!(bias(83,1,2),2);
    }
    #[test] fn manual_control(){
        let target=|thermal|Java_app_alphacam_mobile_StreamPolicy_target(null_mut(),null_mut(),1080,0,thermal,1,18,60);
        assert_eq!(target(0),18_000_000);assert_eq!(target(3),12_000_000);
    }
}
