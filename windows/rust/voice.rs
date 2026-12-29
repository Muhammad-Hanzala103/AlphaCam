// Stateful mono DSP at 48 kHz. The owner supplies one state per stream.
// Parameters are linear amplitudes, precomputed when controls change.
#[no_mangle]
pub unsafe extern "C" fn ac_voice(samples: *mut f32, s: *mut f32, p: *const f32) {
    if samples.is_null() || s.is_null() || p.is_null() { return; }
    let mut envelope = *s;
    let mut gain = *s.add(1);
    let mut low = *s.add(2);
    let mut mid = *s.add(3);
    let mut dc = *s.add(4);
    let mut hold = *s.add(5);
    let mut target = *s.add(6);
    let mut sibilance = *s.add(7);
    let trim = *p;
    let gate = *p.add(1);
    let expand = *p.add(2);
    let threshold = *p.add(3);
    let ratio = *p.add(4);
    let limit = *p.add(5);
    let attack = *p.add(6);
    let release = *p.add(7);
    let hp = *p.add(8);
    let bass = *p.add(9);
    let presence = *p.add(10);
    let air = *p.add(11);
    let deess = *p.add(12);
    for i in 0..960 {
        let x = samples.add(i);
        let raw = if (*x).is_finite() { *x } else { 0.0 };
        dc += hp * (raw - dc);
        let v = (raw - dc) * trim;
        low += 0.026 * (v - low);
        mid += 0.368 * (v - mid);
        let high = v - mid;
        sibilance = high.abs().max(sibilance * 0.998);
        let reduction = deess * ((sibilance - 0.035) * 8.0).clamp(0.0, 0.85);
        let v = low*bass + (mid-low)*presence + high*air*(1.0-reduction);
        envelope = v.abs().max(envelope * 0.999);
        if envelope >= gate { hold = 2880.0; } else { hold -= 1.0; }
        // Recompute the dynamics curve every 0.5 ms. Smooth every sample.
        if i % 24 == 0 {
            target = if hold <= 0.0 {0.0} else if envelope < expand {
                envelope / expand
            } else if envelope > threshold {
                extern "C" {fn powf(x:f32, y:f32)->f32;}
                powf(threshold / envelope, 1.0 - 1.0/ratio)
            } else {1.0};
        }
        gain += (target - gain) * if target < gain {attack} else {release};
        *x = (v * gain).clamp(-limit, limit);
    }
    *s=envelope; *s.add(1)=gain; *s.add(2)=low; *s.add(3)=mid;
    *s.add(4)=dc; *s.add(5)=hold; *s.add(6)=target; *s.add(7)=sibilance;
}
