"""Verify that adding a mod cannot silently alter existing pack files."""
import hashlib
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'tools'))
from update_release import add_record, collect_existing, replace_record


class UpdateReleaseTests(unittest.TestCase):
    def test_explicit_replacement_preserves_every_other_record_and_metadata(self):
        items = {}
        old, new, other = b'old plugin', b'new plugin with fix', b'keep this'
        old_sha = hashlib.sha256(old).hexdigest()
        new_sha = hashlib.sha256(new).hexdigest()
        add_record(items, 'BepInEx/plugins/fix.dll', old, old_sha)
        add_record(items, 'BepInEx/plugins/original.dll', other, hashlib.sha256(other).hexdigest())
        original_other = items['BepInEx/plugins/original.dll']
        before_record = dict(items['BepInEx/plugins/fix.dll'][0])
        replace_record(items, 'BepInEx/plugins/fix.dll', new, new_sha, old_sha)
        self.assertEqual(len(items), 2)
        self.assertEqual(items['BepInEx/plugins/fix.dll'],
                         (dict(before_record, sha256=new_sha, bytes=len(new)), new))
        self.assertEqual(items['BepInEx/plugins/original.dll'], original_other)

    def test_replacement_refuses_unexpected_base_and_changed_download_without_mutation(self):
        old, new = b'old', b'new'
        old_sha, new_sha = hashlib.sha256(old).hexdigest(), hashlib.sha256(new).hexdigest()
        items = {}
        add_record(items, 'BepInEx/plugins/fix.dll', old, old_sha)
        before = dict(items)
        for content, wanted, base in [(new, new_sha, '0' * 64), (b'bad', new_sha, old_sha)]:
            with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
                replace_record(items, 'BepInEx/plugins/fix.dll', content, wanted, base)
            self.assertEqual(items, before)

    def test_replacement_refuses_missing_case_alias_secret_and_unsafe_paths(self):
        items = {}
        data = b'plugin'
        sha = hashlib.sha256(data).hexdigest()
        add_record(items, 'BepInEx/plugins/fix.dll', data, sha)
        for name in ['BepInEx/plugins/FIX.dll', 'BepInEx/plugins/missing.dll',
                     'BepInEx/config/passwords.json', '../outside', 'README.md']:
            with self.assertRaises(ValueError):
                replace_record(items, name, data, sha, sha)

    def test_addition_keeps_original_records_and_bytes(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            (root / 'BepInEx/config').mkdir(parents=True)
            data = b'enabled = true\r\n'
            (root / 'BepInEx/config/mod.cfg').write_bytes(data)
            record = {'path': 'BepInEx/config/mod.cfg', 'bytes': len(data),
                      'sha256': hashlib.sha256(data).hexdigest(), 'preserve': True}
            manifest = {'packages': [{'files': [record]}]}
            items = collect_existing(root, manifest)
            plugin = b'plugin'
            add_record(items, 'BepInEx/plugins/AutoServerPassword.dll', plugin, hashlib.sha256(plugin).hexdigest())
            self.assertEqual(items[record['path']], (record, data))
            self.assertEqual(len(items), 2)
            self.assertFalse(items['BepInEx/plugins/AutoServerPassword.dll'][0]['preserve'])
            (root / record['path']).write_bytes(b'modified')
            with self.assertRaisesRegex(ValueError, 'differs from published pack'):
                collect_existing(root, manifest)

    def test_reject_overwrite_password_store_and_hash_mismatch(self):
        original = b'original'
        sha = hashlib.sha256(original).hexdigest()
        items = {}
        add_record(items, 'BepInEx/plugins/mod.dll', original, sha)
        for name in ['BepInEx/plugins/MOD.dll', 'BepInEx/config/passwords.json', '../outside']:
            with self.assertRaises(ValueError):
                add_record(items, name, original, sha)
        with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
            add_record(items, 'BepInEx/plugins/other.dll', b'wrong', sha)
