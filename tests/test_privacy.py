import unittest
from tools.check_privacy import private_name


class PrivacyTests(unittest.TestCase):
    def test_block_personal_files_in_nested_directories(self):
        for item in ["data/usage_stats.json", "db/activity.db-wal", "foo.db-shm",
                     "session.key", "cache/BOOTSTRAP.ini", "tmp/abc.log.1",
                     "backup/work.sqlite3", ".env.local", "data/software_map.json"]:
            with self.subTest(item=item):
                self.assertTrue(private_name(item))
        self.assertFalse(private_name("tracker/store.py"))
        self.assertFalse(private_name("_internal/sqlite3.dll"))
