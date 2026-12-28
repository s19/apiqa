"""python3 -m unittest tests/k6/test_server.py"""
import importlib.util
import pathlib
import unittest

path = pathlib.Path(__file__).resolve().parents[2] / "deploy" / "k6" / "server.py"
spec = importlib.util.spec_from_file_location("k6_server", path)
server = importlib.util.module_from_spec(spec)
spec.loader.exec_module(server)


class ErrorRate(unittest.TestCase):
    def test_reads_value_key_of_summary_export(self):
        summary = {"metrics": {"http_req_failed": {"value": 0.25, "passes": 5, "fails": 15}}}
        self.assertEqual(server.error_rate(summary), 0.25)

    def test_missing_rate_is_an_error_not_zero(self):
        with self.assertRaises(RuntimeError):
            server.error_rate({"metrics": {}})


if __name__ == "__main__":
    unittest.main()
