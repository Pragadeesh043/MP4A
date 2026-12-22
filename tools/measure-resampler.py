"""Measure the MP4A FFmpeg resampler with generated tones; no music files are read."""
import array
import math
import pathlib
import subprocess
import time

ROOT = pathlib.Path(__file__).resolve().parents[1]
FFMPEG = ROOT / '.tools' / 'ffmpeg' / 'ffmpeg.exe'


def resample(source_rate, target_rate, signal, steep):
    if signal.itemsize != 8:
        raise RuntimeError('Expected 64-bit doubles')
    filter_size, cutoff = (256, '0.97') if steep else (128, '0.91')
    filt = (f'aresample={target_rate}:resampler=swr:tsf=dblp:filter_type=kaiser:'
            f'kaiser_beta=12:filter_size={filter_size}:phase_shift=12:exact_rational=1:cutoff={cutoff}')
    started = time.perf_counter()
    result = subprocess.run([str(FFMPEG), '-v', 'error', '-f', 'f64le', '-ar', str(source_rate),
                             '-ac', '1', '-i', 'pipe:0', '-af', filt, '-f', 'f64le', 'pipe:1'],
                            input=signal.tobytes(), capture_output=True, check=True)
    elapsed = time.perf_counter() - started
    samples = array.array('d')
    samples.frombytes(result.stdout)
    return samples, elapsed


def measure(source_rate, target_rate, frequency, steep):
    tone = array.array('d', (0.5 * math.sin(2 * math.pi * frequency * i / source_rate)
                             for i in range(source_rate * 2)))
    samples, _ = resample(source_rate, target_rate, tone, steep)
    samples = samples[target_rate // 4: -target_rate // 4]
    return math.sqrt(sum(sample * sample for sample in samples) / len(samples))


def measure_impulse(steep):
    signal = array.array('d', [0.0]) * 192000
    signal[96000] = 1.0
    samples, elapsed = resample(96000, 44100, signal, steep)
    peak_index = max(range(len(samples)), key=lambda index: abs(samples[index]))
    peak = abs(samples[peak_index])
    affected = [index - peak_index for index, value in enumerate(samples) if abs(value) >= peak * 1e-4]
    print(f'  Impulse above -80 dB: {min(affected):+d} to {max(affected):+d} samples around peak')
    print(f'  Peak offset: {peak_index - 44100:+d} samples; 2 s transform wall time: {elapsed:.3f} s')


for steep in (False, True):
    reference = measure(96000, 44100, 1000, steep)
    print('Steep' if steep else 'Standard', f'reference RMS {reference:.6f}')
    for frequency in (1000, 10000, 18000, 20000, 21000, 22050, 23000, 24000, 30000):
        rms = measure(96000, 44100, frequency, steep)
        print(f'{frequency:5d} Hz: {20 * math.log10(max(rms, 1e-15) / reference):7.2f} dB')
    measure_impulse(steep)
