"""Synthesises TicketWatch's alert sounds into src/sounds/*.wav (22.05 kHz, 16-bit mono).
Run:  python3 assets/make_sounds.py      (needs numpy + scipy)
All sounds are generated from scratch here, so there are no third-party audio licences to worry about."""
import os
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, fftconvolve

SR = 22050
OUT = os.path.join(os.path.dirname(__file__), '..', 'src', 'sounds')
rng = np.random.default_rng(11)


def t_of(sec):
    return np.arange(int(SR * sec)) / SR


def env_adsr(n, a, d, s, r, sustain_level=0.8):
    e = np.zeros(n)
    A, D, R = int(a * SR), int(d * SR), int(r * SR)
    S = max(0, n - A - D - R)
    e[:A] = np.linspace(0, 1, A, endpoint=False)
    e[A:A + D] = np.linspace(1, sustain_level, D, endpoint=False)
    e[A + D:A + D + S] = sustain_level
    e[A + D + S:A + D + S + R] = np.linspace(sustain_level, 0, R)
    return e


def lowpass(x, hz, order=4):
    return sosfilt(butter(order, hz, 'lowpass', fs=SR, output='sos'), x)


def reverb(x, seconds=1.2, mix=0.25, decay=0.35, tone=2500):
    ir_t = t_of(seconds)
    ir = rng.standard_normal(ir_t.size) * np.exp(-ir_t / decay)
    ir = lowpass(ir, tone, 2)
    ir[0] = 0
    wet = fftconvolve(x, ir)[:x.size]
    return x + mix * wet / (np.max(np.abs(wet)) + 1e-9) * np.max(np.abs(x))


def save(name, x, tail=0.0):
    if tail:
        x = np.concatenate([x, np.zeros(int(SR * tail))])
    fade = int(SR * 0.02)
    x[-fade:] *= np.linspace(1, 0, fade)
    x = x / (np.max(np.abs(x)) + 1e-9) * 0.89
    rms = np.sqrt(np.mean(x ** 2))
    if rms > 0.24:                     # even out loudness between sounds
        x *= 0.24 / rms
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + '.wav'), SR, (x * 32767).astype(np.int16))
    print(name, round(len(x) / SR, 2), 's')


def saw(phase, maxk, f0):
    out = np.zeros_like(phase)
    for k in range(1, 60):
        if k * f0 > maxk:
            break
        out += np.sin(k * phase) / k
    return out


# 1. Fog horn - big ship diaphone with the "grunt" pitch drop (same recipe as v2)
def foghorn():
    blast, tail = 4.0, 2.0
    t = t_of(blast + tail)
    f0 = 98.0
    f = np.full(t.size, f0)
    rise = t < 0.35
    f[rise] = f0 * (0.90 + 0.10 * (t[rise] / 0.35))
    g = (t >= blast - 0.65) & (t < blast)
    f[g] = f0 * (1.0 - 0.24 * ((t[g] - (blast - 0.65)) / 0.65) ** 1.6)
    f[t >= blast] = f0 * 0.76
    f *= 1 + 0.004 * np.sin(2 * np.pi * 5.2 * t)
    ph1 = 2 * np.pi * np.cumsum(f) / SR
    ph2 = 2 * np.pi * np.cumsum(f * 1.0075) / SR
    sig = saw(ph1, 3000, f0) + 0.7 * saw(ph2, 3000, f0)
    e = np.zeros(t.size)
    a = t < 0.4
    e[a] = (t[a] / 0.4) ** 2 * (3 - 2 * (t[a] / 0.4))
    e[(t >= 0.4) & (t < blast - 0.25)] = 1
    r = (t >= blast - 0.25) & (t < blast)
    e[r] = 1 - (t[r] - (blast - 0.25)) / 0.25
    sig *= e
    noise = sosfilt(butter(2, [150, 900], 'bandpass', fs=SR, output='sos'), rng.standard_normal(t.size))
    sig = np.tanh(2.2 * (sig / np.max(np.abs(sig)) + 0.08 * noise * e))
    sig = lowpass(sig, 2200)
    sig = sosfilt(butter(2, 45, 'highpass', fs=SR, output='sos'), sig)
    save('foghorn', reverb(sig, 2.2, 0.35, 0.55, 1200))


# 2. Ship's bell - struck brass bell, rung "ding-ding, ding-ding"
def shipbell():
    total = t_of(3.4)
    out = np.zeros(total.size)
    f0 = 620.0
    partials = [(0.5, 0.35, 2.4), (1.0, 1.0, 2.0), (1.19, 0.5, 1.6), (1.51, 0.35, 1.2), (2.0, 0.45, 1.0),
                (2.51, 0.2, 0.7), (2.66, 0.18, 0.6), (3.01, 0.12, 0.5), (4.1, 0.06, 0.3)]
    for start in (0.0, 0.32, 1.1, 1.42):
        i0 = int(start * SR)
        tt = total[:total.size - i0]
        strike = np.zeros(tt.size)
        for ratio, amp, dec in partials:
            strike += amp * np.sin(2 * np.pi * f0 * ratio * tt + rng.uniform(0, 6.28)) * np.exp(-tt / dec)
        click = rng.standard_normal(tt.size) * np.exp(-tt / 0.004) * 0.3
        out[i0:] += strike + click
    save('shipbell', reverb(out, 1.0, 0.2, 0.3, 4000))


# 3. Klaxon - vintage car horn "a-OO-ga", twice
def klaxon():
    one = t_of(0.75)
    f = np.where(one < 0.3, 150 + (330 - 150) * (one / 0.3) ** 0.7, 330 - 20 * (one - 0.3))
    ph = 2 * np.pi * np.cumsum(f) / SR
    tone = np.sign(np.sin(ph)) * 0.6 + saw(ph, 4000, 150) * 0.5
    tone = np.tanh(3 * tone) * env_adsr(one.size, 0.02, 0.05, 0, 0.12, 0.9)
    tone = sosfilt(butter(2, [250, 3500], 'bandpass', fs=SR, output='sos'), tone)
    gap = np.zeros(int(0.18 * SR))
    save('klaxon', np.concatenate([tone, gap, tone]), tail=0.2)


# 4. Two-tone siren - European "nee-naw"
def siren():
    t = t_of(3.0)
    hi = (np.floor(t / 0.5) % 2) == 0
    f = np.where(hi, 587.0, 440.0)
    f = lowpass(f, 30, 1)                     # small glide between the two notes
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = np.sign(np.sin(ph)) * 0.5 + 0.5 * np.sin(2 * ph)
    x = lowpass(x, 2800) * env_adsr(t.size, 0.03, 0.01, 0, 0.1, 1.0)
    save('siren', reverb(x, 0.8, 0.12, 0.2))


# 5. Gentle chime - three soft bell notes going up
def chime():
    total = t_of(2.4)
    out = np.zeros(total.size)
    for k, (start, f) in enumerate([(0.0, 1046.5), (0.22, 1318.5), (0.44, 1568.0)]):
        i0 = int(start * SR)
        tt = total[:total.size - i0]
        note = (np.sin(2 * np.pi * f * tt) + 0.25 * np.sin(2 * np.pi * 2.76 * f * tt) * np.exp(-tt / 0.15)) * np.exp(-tt / 0.7)
        out[i0:] += note * (0.9 + 0.1 * k)
    save('chime', reverb(out, 1.0, 0.25, 0.4, 6000))


# 6. Retro game jingle - 8-bit "level up"
def retro():
    notes = [523.25, 659.25, 783.99, 1046.5, 783.99, 1046.5, 1318.5]
    lens = [0.09, 0.09, 0.09, 0.18, 0.09, 0.09, 0.45]
    parts = []
    for f, L in zip(notes, lens):
        tt = t_of(L)
        sq = np.sign(np.sin(2 * np.pi * f * tt)) * 0.5 + 0.25 * np.sign(np.sin(2 * np.pi * f * 2 * tt))
        parts.append(sq * env_adsr(tt.size, 0.003, 0.03, 0, 0.03, 0.7))
    save('retro', lowpass(np.concatenate(parts), 6000, 2), tail=0.25)


# 7. Alarm clock - classic beep-beep-beep-beep, twice
def alarmclock():
    beep = t_of(0.09)
    b = (np.sign(np.sin(2 * np.pi * 1000 * beep)) * 0.6 + 0.4 * np.sin(2 * np.pi * 2000 * beep)) * env_adsr(beep.size, 0.003, 0.0, 0, 0.01, 1.0)
    gap = np.zeros(int(0.07 * SR))
    group = np.concatenate([b, gap] * 4)
    pause = np.zeros(int(0.45 * SR))
    save('alarmclock', lowpass(np.concatenate([group, pause, group]), 5000, 2), tail=0.15)


# 8. Gong - deep temple gong that swells and shimmers
def gong():
    t = t_of(4.0)
    f0 = 110.0
    out = np.zeros(t.size)
    for ratio, amp, dec, swell in [(1.0, 1.0, 2.2, 0.0), (1.48, 0.6, 1.8, 0.15), (2.13, 0.5, 1.5, 0.3), (2.71, 0.4, 1.2, 0.45),
                                   (3.3, 0.3, 1.0, 0.5), (4.2, 0.2, 0.8, 0.6), (5.4, 0.12, 0.6, 0.7)]:
        e = np.exp(-t / dec) * (1 - np.exp(-t / (0.02 + swell)))
        wob = 1 + 0.003 * np.sin(2 * np.pi * (3 + ratio) * t)
        out += amp * np.sin(2 * np.pi * f0 * ratio * np.cumsum(wob) / SR + rng.uniform(0, 6.28)) * e
    out += rng.standard_normal(t.size) * np.exp(-t / 0.01) * 0.4
    save('gong', reverb(lowpass(out, 5000), 1.5, 0.2, 0.6, 3000))


if __name__ == '__main__':
    for fn in (foghorn, shipbell, klaxon, siren, chime, retro, alarmclock, gong):
        fn()
