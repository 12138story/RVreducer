"""Real DLL regression; bending references come from independent formula evaluation."""
import argparse
import ctypes
import json
import math
import os
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('dll', type=Path)
parser.add_argument('--dependency-dir', action='append', default=[])
args = parser.parse_args()
handles = [os.add_dll_directory(str(Path(p).resolve()))
           for p in [str(args.dll.resolve().parent), *args.dependency_dir]]
lib = ctypes.CDLL(str(args.dll.resolve()))
call = lib.CalInvGearStress2
call.argtypes = [ctypes.POINTER(ctypes.c_int), ctypes.POINTER(ctypes.c_double),
                 ctypes.POINTER(ctypes.c_double)]
call.restype = None
fixture = json.loads(Path(__file__).with_name('example1.json').read_text(encoding='utf-8'))
for name, case in fixture['cases'].items():
    output = (ctypes.c_double * 284)()
    call((ctypes.c_int * 34)(*fixture['divide']),
         (ctypes.c_double * 174)(*case['input']), output)
    assert all(math.isfinite(v) for v in output), name + ': non-finite output'
    for index, expected in case['expected'].items():
        actual = output[int(index)]
        assert abs(actual - expected) < 1e-6, (name, index, actual, expected)
    print('PASS:', name)
