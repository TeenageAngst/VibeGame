"""Let unittest discover plain test_* functions (pytest-style) with stdlib only."""

import inspect
import unittest


def collect(namespace):
    """Return a unittest `load_tests` hook that wraps test_* functions."""

    def load_tests(loader, standard_tests, pattern):
        suite = unittest.TestSuite()
        for name, obj in sorted(namespace.items()):
            if name.startswith("test_") and inspect.isfunction(obj):
                suite.addTest(unittest.FunctionTestCase(obj, description=name))
        return suite

    return load_tests
