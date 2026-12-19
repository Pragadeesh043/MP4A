# Fidelity and DSP

Audio/Playback/Playback.cs:495–549 uses double samples for processed routes. Mix:607–637 applies 0.5 for more than two inputs. A coherent 5.1 left sum can reach (1 + 0.7071 + 0.7071 + 0.35) / 2 = 1.3821, about +2.81 dBFS at unity. This is a mathematical peak, not an observed clip. Cable maps matching labels directly. Unknown labels may receive the generic center weight on downmix.

Audio/Dsp/Dsp.cs:54–61,136–175,217–224 derives loudness gain, crossfades filter sets, smooths volume, applies convolution and conditionally limits. Cavern requests at least 1 dB headroom when protected. DSP bypass can still include spatial rendering or downmix. Exclusive DSP uses Quantizer.Write with configured dither. Shared output narrows to float. Cable rate conversion can apply input headroom (Audio/Playback/AudioSource.cs:66–73, Audio/Decoding/PcmDecoder.cs:23–31). Precision expansion adds processing range, not source detail.

ImpulseResponse.Load checks finite values and a 131,072-frame limit. PartitionedFir uses 512-frame partitions and 1,024-point transforms (Audio/Dsp/Convolution.cs:7–27,46–92). Maximum length means 256 partitions per channel. Sweep response, alias rejection, true-peak intersample limits, denormal CPU cost and filter stability under extreme Q **Not verified**.

Direct integer payload bypasses DSP, but output Ramp modifies startup and fades (R1). AudioSource can place two tracks in one block, while Fill chooses one normalization value from decoder.Current (R4). Validate the actual boundary before claiming seamless loudness.
