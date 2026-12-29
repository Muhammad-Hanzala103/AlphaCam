#![no_std]
mod picture;
mod voice;
use core::ffi::{c_char, c_void};
use core::ptr::{null, null_mut};

#[panic_handler]
fn panic(_: &core::panic::PanicInfo)->! { unsafe { core::arch::asm!("ud2", options(noreturn)) } }

// The MSVC target references this marker whenever a translation unit uses floats.
#[no_mangle]
pub static _fltused:i32=0;
type Handle=*mut c_void;
extern "C" {
    fn sqlite3_open16(path:*const u16,db:*mut Handle)->i32;
    fn sqlite3_close(db:Handle)->i32;
    fn sqlite3_prepare_v2(db:Handle,query:*const c_char,len:i32,st:*mut Handle,tail:*const *const c_char)->i32;
    fn sqlite3_bind_int(st:Handle,index:i32,value:i32)->i32;
    fn sqlite3_step(st:Handle)->i32;
    fn sqlite3_column_int(st:Handle,index:i32)->i32;
    fn sqlite3_finalize(st:Handle)->i32;
    fn sqlite3_busy_timeout(db:Handle,ms:i32)->i32;
}
struct Db(Handle);
struct Statement(Handle);
impl Drop for Db {fn drop(&mut self){unsafe{sqlite3_close(self.0);}}}
impl Drop for Statement {fn drop(&mut self){unsafe{sqlite3_finalize(self.0);}}}
impl Db {
    fn prepare(&self,sql:&'static core::ffi::CStr)->Option<Statement>{
        let mut ptr=null_mut();
        if unsafe{sqlite3_prepare_v2(self.0,sql.as_ptr(),-1,&mut ptr,null())}==0 && !ptr.is_null(){
            Some(Statement(ptr))
        }else{None}
    }
}
// One atomic record. Bits 0..3 are mute, noise reduction, cable, discovery.
// Bits 4..5 identify preview off, 15, 30 or 60 FPS. No audio or device identifiers.
#[no_mangle]
pub unsafe extern "C" fn ac_settings(path:*const u16,value:i32)->i32{
    if path.is_null() || !(-1..=63).contains(&value){return -2}
    let mut raw=null_mut();
    let rc=sqlite3_open16(path,&mut raw);
    let db=Db(raw);
    if rc!=0{return -2}
    sqlite3_busy_timeout(raw,350);
    let Some(schema)=db.prepare(c"CREATE TABLE IF NOT EXISTS preferences(id INTEGER PRIMARY KEY CHECK(id=1), bits INTEGER NOT NULL CHECK(bits BETWEEN 0 AND 63))") else{return -2};
    if sqlite3_step(schema.0)!=101{return -2}
    drop(schema);
    if value<0{
        let Some(query)=db.prepare(c"SELECT bits FROM preferences WHERE id=1") else{return -2};
        match sqlite3_step(query.0){
            100=>sqlite3_column_int(query.0,0),
            101=>-1,
            _=>-2
        }
    }else{
        let Some(save)=db.prepare(c"INSERT OR REPLACE INTO preferences(id,bits) VALUES(1,?)") else{return -2};
        if sqlite3_bind_int(save.0,1,value)==0 && sqlite3_step(save.0)==101 {value}else{-2}
    }
}

// One fixed 20 ms block, in caller owned memory. No heap allocation in the audio loop.
#[no_mangle]
pub unsafe extern "C" fn ac_audio(state:*mut f32,input:*const f32,out:*mut u8,reduce:i32,mute:i32)->i32{
    if state.is_null() || input.is_null() || out.is_null(){return -1}
    let mut prev=*state;
    let mut filter=*state.add(1);
    let mut gain=*state.add(2);
    let mut noise=*state.add(3);
    let mut block=[0f32;960];
    let mut power=0.0;
    for (i,x) in block.iter_mut().enumerate(){
        let v=*input.add(i);
        let v=if v.is_finite(){v.clamp(-1.0,1.0)}else{0.0};
        filter=0.988*(filter+v-prev);
        prev=v;
        *x=if reduce!=0{filter}else{v};
        power+=*x * *x;
    }
    let rms=core::arch::x86_64::_mm_cvtss_f32(core::arch::x86_64::_mm_sqrt_ss(core::arch::x86_64::_mm_set_ss(power/960.0)));
    noise=(noise+(rms-noise)*if rms<noise{0.15}else{0.001}).clamp(0.0004,0.012);
    let target=if reduce!=0{((rms/noise-1.2)*0.75).clamp(0.07,1.0)}else{1.0};
    let step=if target>gain{0.014}else{0.00032};
    let mut peak=0;
    for (i,x) in block.iter().enumerate(){
        gain+=(target-gain)*step;
        let v=if mute!=0{0}else{(*x*gain*8388608.0).clamp(-8388608.0,8388607.0) as i32};
        peak=peak.max(v.abs());
        *out.add(i*3)=v as u8;
        *out.add(i*3+1)=(v>>8) as u8;
        *out.add(i*3+2)=(v>>16) as u8;
    }
    *state=prev;*state.add(1)=filter;*state.add(2)=gain;*state.add(3)=noise;
    peak
}

// Limit preview work when the decoder falls behind, without changing the output stream.
#[no_mangle]
pub extern "C" fn ac_preview_limit(requested:i32, nominal:i32, frames:i32, elapsed_ms:i64)->i32{
    if !matches!(requested,15|30|60) || !matches!(nominal,30|60){return 0}
    let cap=requested.min(nominal);
    if elapsed_ms<750 || frames<0 {return cap}
    let delivered=frames as i64*1000;
    let expected=elapsed_ms.saturating_mul(nominal as i64);
    if delivered*10<expected.saturating_mul(7){cap.min(10)}
    else if delivered*10<expected.saturating_mul(9){cap.min(15)}
    else {cap}
}
