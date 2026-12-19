from types import SimpleNamespace

import numpy as np
import torch

def mossformer(data, sample_rate, stem, assets):
    from mossformer2_ss.mossformer2 import MossFormer2_SS_16K
    import yaml

    config = yaml.safe_load((assets / "MossFormer2_SS_16K.yaml").read_text("utf8"))
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    model = MossFormer2_SS_16K(SimpleNamespace(**config)).model
    checkpoint = torch.load(assets / "moss16.pt", map_location="cpu", weights_only=True)
    model.load_state_dict(checkpoint.get("model", checkpoint), strict=True)
    model.eval().to(device)

    mono = data.mean(axis=1)
    # Match the speaker order in adjacent windows before crossfading.
    window = 4 * sample_rate
    overlap = sample_rate // 2
    estimates = np.zeros((2, len(mono)), dtype=np.float32)
    with torch.inference_mode():
        for start in range(0, len(mono), window - overlap):
            block = mono[start:start + window]
            padded = np.pad(block, (0, max(0, 1024 - len(block))))
            wave = torch.from_numpy(padded[None]).to(device)
            current = torch.cat(model(wave), dim=0).cpu().numpy()[:, :len(block)]
            if start:
                shared = min(overlap, len(block))
                previous = estimates[:, start:start + shared]
                left = previous / np.maximum(np.linalg.norm(previous, axis=1, keepdims=True), 1e-8)
                right = current[:, :shared]
                right = right / np.maximum(np.linalg.norm(right, axis=1, keepdims=True), 1e-8)
                scores = left @ right.T
                if scores[0, 1] + scores[1, 0] > scores[0, 0] + scores[1, 1]:
                    current = current[::-1]
                ramp = np.linspace(0, 1, shared, dtype=np.float32)
                current[:, :shared] = previous * (1 - ramp) + current[:, :shared] * ramp
            estimates[:, start:start + len(block)] = current
            if start + len(block) == len(mono):
                break
    # The checkpoint does not preserve absolute gain. Scale both outputs together.
    peak = np.max(np.abs(estimates))
    if peak > 1e-8:
        estimates *= np.max(np.abs(mono)) / peak
    return estimates[{"speaker_a": 0, "speaker_b": 1}[stem]]

def bandit_split(data, sample_rate, stem, assets):
    from ml_collections import ConfigDict
    from modules.bandit_v2.bandit import Bandit
    from utils.utils import demix

    stems = ["speech", "music_vocals", "music_instrumental", "sfx"]
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    checkpoint = torch.load(assets / "bandit-split.ckpt", map_location="cpu",
                            weights_only=True, mmap=True)
    state = {key.removeprefix("model."): value for key, value in checkpoint["state_dict"].items()
             if key.startswith("model.")}

    model = Bandit(in_channels=1, stems=stems, fs=sample_rate,
                   n_sqm_modules=8, rnn_type="GRU")
    model.load_state_dict(state, strict=True)
    model.eval().to(device)
    config = ConfigDict({
        "audio": {"chunk_size": 8 * sample_rate},
        "inference": {"num_overlap": 8, "batch_size": 1},
        "training": {"instruments": stems, "target_instrument": None, "use_amp": False},
    })
    return demix(config, model, data.T.copy(), device, pbar=True)[stem].T



