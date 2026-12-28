"""Let unittest discover plain test_* functions (pytest-style) with stdlib only."""

import inspect
import shutil
import tempfile
import unittest
from pathlib import Path


def _needs_tmp(fn):
    return "tmp_path" in inspect.signature(fn).parameters


def collect(namespace):
    """Return a unittest `load_tests` hook that wraps test_* functions."""

    def load_tests(loader, standard_tests, pattern):
        suite = unittest.TestSuite()
        for name, obj in sorted(namespace.items()):
            if name.startswith("test_") and inspect.isfunction(obj):
                if _needs_tmp(obj):
                    def run(fn=obj):
                        tmp = Path(tempfile.mkdtemp(prefix="char3d_test_"))
                        try:
                            fn(tmp)
                        finally:
                            shutil.rmtree(tmp, ignore_errors=True)
                    suite.addTest(unittest.FunctionTestCase(run, description=name))
                else:
                    suite.addTest(unittest.FunctionTestCase(obj, description=name))
        return suite

    return load_tests
