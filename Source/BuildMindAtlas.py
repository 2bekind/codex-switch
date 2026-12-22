# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

from pathlib import Path
import gzip
import hashlib
import sys

import numpy as np
from scipy import ndimage as ndi
from skimage.measure import marching_cubes


def extract(path):
    raw = Path(path).read_bytes()
    if hashlib.sha256(raw).hexdigest() != "d40a8b7d3adc1e8bec3c276a895db6aaed913aa83a2161015da1083face636ae":
        raise ValueError("Expected hncma-atlas.nrrd from the revision listed in MindAtlas.txt")
    labels = np.frombuffer(gzip.decompress(raw.split(b"\n\n", 1)[1]), "<i2").reshape((256,) * 3)
    mask = (labels > 0) & (labels < 4000)
    mask[np.isin(labels, [3, 77, 78, 85, 215, 216, 3008, 3011, 3012])] = False
    components, _ = ndi.label(mask)
    brain = ndi.binary_fill_holes(components == 1 + np.argmax(np.bincount(components.ravel())[1:]))
    return brain.astype("f"), labels


def regions(labels):
    parcel = labels % 1000
    cortex = (labels >= 1000) & (labels <= 2108)
    region = np.zeros(len(labels), dtype=np.uint32)
    for i, ids in (
        (1, [3, 12, 14, 18, 19, 20, 27, 28, 32]),
        (2, [8, 25, 29, 31, 108]),
        (3, [1, 6, 7, 9, 15, 16, 30, 33, 34]),
        (4, [5, 11, 13, 21]),
        (6, [17, 22, 24]),
    ):
        region[cortex & np.isin(parcel, ids)] = i
    region[((labels >= 300) & (labels <= 377)) | np.isin(labels, [7, 8, 46, 47])] = 5
    region[np.isin(labels, [35, 40, 61])] = 7
    return region


def sample(volume, labels):
    rng = np.random.default_rng(20261219)
    vertices, faces, normals, _ = marching_cubes(ndi.gaussian_filter(volume, .72), .5)
    origin = (vertices.min(0) + vertices.max(0)) / 2
    scale = np.ptp(vertices, 0).max() / 2
    print(len(vertices), len(faces), origin, scale)
    a, b, c = vertices[faces].transpose(1, 0, 2)
    cdf = np.linalg.norm(np.cross(a - c, b - c), axis=1).cumsum(dtype="d")
    n = 720000
    chosen = faces[np.searchsorted(cdf, rng.random(n) * cdf[-1])]
    r, u = rng.random((2, n), dtype="f")
    r = np.sqrt(r)
    bary = np.column_stack((1 - r, r * (1 - u), r * u))
    xyz = np.einsum("ni,nij->nj", bary, vertices[chosen])
    normal = np.einsum("ni,nij->nj", bary, normals[chosen])
    normal /= np.maximum(1e-6, np.linalg.norm(normal, axis=1)[:, None])
    kind = regions(ndi.map_coordinates(labels, (xyz - normal * .65).T, order=0))
    missing = kind == 0
    kind[missing] = regions(ndi.map_coordinates(labels, (xyz[missing] - normal[missing] * 1.25).T, order=0))
    shade = np.zeros(n, dtype="f")
    for sigma, weight in [(2.6, .6), (6.2, .4)]:
        blur = ndi.gaussian_filter(volume, sigma)
        coverage = ndi.map_coordinates(blur, (xyz + normal * sigma * .24).T, order=1)
        shade += weight * np.clip((.7 - coverage) / .4, .02, 1)
    keep = np.flatnonzero(shade > .07)
    cells = np.floor(xyz[keep] / .54).astype("i")
    ids = keep[np.unique(cells @ [1, 512, 262144], return_index=True)[1]]
    rng.shuffle(ids)
    ids = ids[:185000]
    print(len(ids), np.quantile(shade[ids], [.1, .5, .9]), np.bincount(kind[ids]))
    axes = np.array([-1, -1, 1])
    points = (xyz[ids] - origin) / scale * axes, normal[ids] * axes, shade[ids], kind[ids]
    return points, origin, scale


def encode(xyz, normals, shade, kind):
    points = np.empty((len(xyz), 8), np.uint8)
    x, y, z = np.rint(512 + xyz * 510).astype("<u4").T
    packed = x | y << 10 | z << 20 | (kind & 3) << 30
    points[:, :4] = packed.astype("<u4").view(np.uint8).reshape((-1, 4))
    points[:, 4:7] = np.rint(127.5 * (1 + normals))
    points[:, 7] = np.rint(shade * 127).astype(np.uint8) | (kind >> 2) << 7
    return points.tobytes()


def verify(data, volume, origin, scale):
    packed = np.frombuffer(data, dtype="<u4")[::2]
    regions = (packed >> 30) | (np.frombuffer(data, np.uint8)[7::8] >> 7) << 2
    if len(np.unique(regions)) != 8:
        raise ValueError("Missing atlas regions")
    xyz = np.column_stack([(packed >> shift) & 1023 for shift in (0, 10, 20)])
    points = origin + (xyz.astype(float) - 512) * [-1, -1, 1] * (scale / 510)
    for axis, view in enumerate(("lateral", "superior", "frontal")):
        expected = volume.max(axis=axis) > 0
        mask = np.zeros_like(expected)
        mask[tuple(np.delete(np.rint(points).astype(int), axis, axis=1).T)] = True
        actual = ndi.binary_fill_holes(ndi.binary_closing(mask, iterations=1))
        overlap = np.count_nonzero(actual & expected) / np.count_nonzero(actual | expected)
        print(view, "silhouette IoU", round(overlap, 5))
        if overlap < .95:
            raise ValueError(f"{view} projection diverges from atlas")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Usage: python BuildMindAtlas.py hncma-atlas.nrrd Mind.bin")
    volume, labels = extract(sys.argv[1])
    points, origin, scale = sample(volume, labels)
    data = encode(*points)
    verify(data, volume, origin, scale)
    Path(sys.argv[2]).write_bytes(data)
