"""Policy/value network for the packed, player-relative observation in Encoder.cs."""
import torch
from torch import nn
from torch.nn import functional as F

CHECKPOINT_VERSION = 5  # Plague defeats have a distinct value below an ordinary loss.
PLAGUE_LOSS = -2.0


class Block(nn.Module):
    def __init__(self):
        super().__init__()
        self.body = nn.Sequential(
            nn.Conv2d(32, 32, 3, padding=1, bias=False), nn.GroupNorm(4, 32), nn.SiLU(),
            nn.Conv2d(32, 32, 3, padding=1, bias=False), nn.GroupNorm(4, 32))

    def forward(self, x, mask):
        return F.silu(x + self.body(x)) * mask


class Network(nn.Module):
    """Spatial residual trunk and a shared scorer for each legal candidate."""
    def __init__(self, side, k):
        super().__init__()
        self.side, self.k = side, k
        self.stem = nn.Conv2d(12, 32, 3, padding=1)
        self.context = nn.Sequential(nn.Linear(96, 64), nn.SiLU(), nn.Linear(64, 32))
        self.blocks = nn.ModuleList(Block() for _ in range(3))
        self.condition = nn.Sequential(nn.Linear(64, 64), nn.SiLU())
        self.value = nn.Sequential(nn.Linear(64, 32), nn.SiLU(), nn.Linear(32, 2), nn.Tanh())
        self.piece = nn.Embedding(21, 8)
        # 32 placement + 32 target + 64 board/global + 8 shape + 21 action features
        self.policy = nn.Sequential(nn.Linear(157, 64), nn.SiLU(), nn.Linear(64, 1))
        nn.init.zeros_(self.policy[-1].weight)
        nn.init.zeros_(self.policy[-1].bias)
        self.register_buffer("scales", torch.tensor(
            [1, 1, 1, 1, 5, 5, 64, 64, 21, 5, 5, 10, 10, 10, 10, 10, 1, 1, 1, 5, 5], dtype=torch.float))

    def forward(self, raw):
        n = len(raw)
        end = 384 + self.k * 64
        g = raw[:, :384].view(torch.float32)
        a = raw[:, 384:end].view(torch.int16).reshape(n, self.k, 32)
        board = raw[:, end:].reshape(n, self.side, self.side, 12).float().permute(0, 3, 1, 2)
        context = self.context(torch.asinh(g))
        mask = board[:, :1]
        x = self.stem(board)
        mask = mask.to(x.dtype)
        x = F.silu(x + context[:, :, None, None]) * mask
        for block in self.blocks:
            x = block(x, mask)
        pooled = x.sum((2, 3), dtype=torch.float32) / mask.sum((2, 3)).clamp_min(1)
        shared = self.condition(torch.cat((pooled, context.float()), 1))
        value = self.value(shared).float()
        # Input 0 is the public Plague toggle. Extend only the negative
        # range in those games, keeping neutral at zero and Classic unchanged.
        value = torch.where((g[:, :1] > 0) & (value < 0), value * -PLAGUE_LOSS, value)
        flat = x.permute(0, 2, 3, 1).reshape(n, -1, 32)
        # Gather the two footprints separately. Adjacent black shapes can be
        # different targets even when a new placement touches both.
        indices = torch.cat((a[:, :, :5], a[:, :, 24:29]), 2).long().reshape(n, -1)
        selected = flat.gather(1, (indices-1).clamp_min(0).unsqueeze(-1).expand(-1, -1, 32))
        cells = (selected * (indices > 0).unsqueeze(-1)).reshape(n, self.k, 2, 5, 32).sum(3)
        sizes = torch.stack((a[:, :, 11], a[:, :, 30]), 2).float().clamp_min(1)
        coords = (cells / sizes.unsqueeze(-1)).reshape(n, self.k, 64)
        attributes = torch.cat((a[:, :, 6:24], a[:, :, 29:]), 2).float()
        features = torch.cat((coords, shared[:, None].expand(-1, self.k, -1).float(),
                              self.piece(a[:, :, 14].long()), attributes / self.scales), 2)
        logits = self.policy(features).squeeze(-1).float().masked_fill(a[:, :, 5] == 0, -1e4)
        return logits, value


class Inference:
    """Replay a fixed-size CUDA graph. The optimizer updates weights in place."""
    def __init__(self, model, batch, size, device, graph):
        self.model, self.device = model, device
        self.inputs = torch.zeros((batch, size), dtype=torch.uint8, device=device)
        self.graph = None
        self.gpu = device.type == "cuda"
        if graph and self.gpu:
            stream = torch.cuda.Stream()
            stream.wait_stream(torch.cuda.current_stream())
            with torch.cuda.stream(stream):
                for _ in range(3):
                    self.forward()
            torch.cuda.current_stream().wait_stream(stream)
            self.graph = torch.cuda.CUDAGraph()
            with torch.cuda.graph(self.graph):
                self.fixed = self.forward()

    @torch.no_grad()
    def forward(self):
        with torch.autocast(device_type=self.device.type, dtype=torch.bfloat16,
                            enabled=self.gpu, cache_enabled=False):
            logits, values = self.model(self.inputs)
        return torch.cat((logits.softmax(1), values), 1)

    def predict(self, obs):
        self.inputs.copy_(torch.from_numpy(obs))
        if self.graph is None:
            out = self.forward()
        else:
            self.graph.replay()
            out = self.fixed
        return out.cpu().numpy()
