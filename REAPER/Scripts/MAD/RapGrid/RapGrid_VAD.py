"""Local-only Silero v4 adapter; input: mono 16 kHz float32 PCM, output: speech spans."""
import sys
from pathlib import Path
import numpy as np
import onnxruntime as ort

def speech_spans(audio, model):
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = opts.inter_op_num_threads = 1
    session = ort.InferenceSession(str(model), opts, providers=['CPUExecutionProvider'])
    h = np.zeros((2, 1, 64), np.float32)
    c = h.copy()
    spans, start, silence = [], None, None
    for i in range(0, len(audio), 512):
        chunk = np.pad(audio[i:i+512], (0, max(0, 512-len(audio[i:i+512]))))
        prob, h, c = session.run(None, dict(input=chunk[None], sr=np.array(16000, np.int64), h=h, c=c))
        p = float(prob[0, 0])
        if p >= .5:
            if start is None: start = i
            silence = None
        elif p < .35 and start is not None:
            if silence is None: silence = i
            if i-silence >= 2560:  # do not remove stop closures / short unvoiced consonants
                spans.append((max(0, start/16000-.10), min(len(audio)/16000, silence/16000+.10)))
                start = silence = None
    if start is not None: spans.append((max(0, start/16000-.10), len(audio)/16000))
    merged = []
    for a, b in spans:
        if merged and a <= merged[-1][1]: merged[-1] = (merged[-1][0], max(b, merged[-1][1]))
        else: merged.append((a,b))
    return merged

if __name__ == '__main__':
    try:
        spans = speech_spans(np.fromfile(sys.argv[1], dtype='<f4'), sys.argv[2])
        print('OK')
        for a,b in spans: print(f'{a:.6f} {b:.6f}')
    except Exception as exc:
        print('ERROR '+str(exc))
        sys.exit(1)
