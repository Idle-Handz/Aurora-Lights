"""Regression checks for ELF and JNI field validation; no Android SDK needed."""
import importlib.util
from pathlib import Path
import struct
import sys
import unittest

sys.dont_write_bytecode = True
spec = importlib.util.spec_from_file_location(
    "play_bundle", Path(__file__).with_name("verify-google-play-bundle.py"))
validator = importlib.util.module_from_spec(spec)
spec.loader.exec_module(validator)


def elf(*headers):
    data = bytearray(64 + len(headers) * 56)
    data[:6] = b"\x7fELF\x02\x01"
    struct.pack_into("<H", data, 18, 183)
    struct.pack_into("<Q", data, 32, 64)
    struct.pack_into("<HH", data, 54, 56, len(headers))
    for index, header in enumerate(headers):
        struct.pack_into("<IIQQQQQQ", data, 64 + index * 56, *header)
    return data


def load(start, size, alignment=16384):
    return (1, 6, start, start, start, size, size, alignment)


def relro(start, size):
    return (0x6474E552, 4, start, start, start, size, size, 1)


def dex(fields, defined=True):
    """Minimal tables for (owner, name, field_type); no executable method bodies."""
    strings = sorted({value for field in fields for value in field})
    types = sorted({value for owner, _, field_type in fields for value in (owner, field_type)})
    string_offset = 112
    type_offset = string_offset + len(strings) * 4
    field_offset = type_offset + len(types) * 4
    class_offset = field_offset + len(fields) * 8
    data = bytearray(class_offset + len(fields) * 32)
    data[:8] = b"dex\n039\0"
    for header, count, offset in ((56, len(strings), string_offset),
                                  (64, len(types), type_offset),
                                  (80, len(fields), field_offset),
                                  (96, len(fields), class_offset)):
        struct.pack_into("<II", data, header, count, offset)
    for index, value in enumerate(strings):
        struct.pack_into("<I", data, string_offset + index * 4, len(data))
        data.extend(bytes([len(value)]) + value.encode() + b"\0")
    for index, value in enumerate(types):
        struct.pack_into("<I", data, type_offset + index * 4, strings.index(value))
    for index, (owner, name, field_type) in enumerate(fields):
        struct.pack_into("<HHI", data, field_offset + index * 8,
                         types.index(owner), types.index(field_type), strings.index(name))
        if defined:
            struct.pack_into("<I", data, class_offset + index * 32 + 24, len(data))
            data.extend(bytes([1, 0, 0, 0, index, 0x19]))
    return data


class JniFieldTests(unittest.TestCase):
    def setUp(self):
        self.fields = [(owner, name, owner) for owner, name in sorted(validator.JNI_STORAGE_FIELDS)]

    def test_accepts_required_definitions_across_dex_files(self):
        validator.validate_jni_storage_fields([dex(self.fields[:1]), dex(self.fields[1:])])

    def test_rejects_field_references_without_definitions(self):
        with self.assertRaisesRegex(ValueError, "SecureStorage JNI fields"):
            validator.validate_jni_storage_fields([dex(self.fields, defined=False)])

    def test_rejects_removed_encryption_constant(self):
        with self.assertRaisesRegex(ValueError, "SecureStorage JNI fields"):
            validator.validate_jni_storage_fields([dex(self.fields[1:])])

    def test_rejects_renamed_field(self):
        owner, _, field_type = self.fields[0]
        with self.assertRaisesRegex(ValueError, "SecureStorage JNI fields"):
            validator.validate_jni_storage_fields([dex([(owner, "renamed", field_type)] + self.fields[1:])])

    def test_rejects_changed_jni_field_descriptor(self):
        owner, name, _ = self.fields[0]
        with self.assertRaisesRegex(ValueError, "SecureStorage JNI fields"):
            validator.validate_jni_storage_fields([dex([(owner, name, "I")] + self.fields[1:])])


class ElfCompatibilityTests(unittest.TestCase):
    def test_accepts_relro_with_gap_before_next_writable_segment(self):
        validator.validate_elf("padded.so", elf(
            load(0x4000, 0x1000), relro(0x4000, 0x1000), load(0x8000, 0x1000)))

    def test_rejects_writable_data_after_relro_in_same_page(self):
        with self.assertRaisesRegex(ValueError, "overlaps writable"):
            validator.validate_elf("unsafe.so", elf(
                load(0x4000, 0x2000), relro(0x4000, 0x1000)))

    def test_rejects_writable_data_before_relro_in_same_page(self):
        with self.assertRaisesRegex(ValueError, "overlaps writable"):
            validator.validate_elf("unsafe.so", elf(
                load(0x4000, 0x4000), relro(0x5000, 0x3000)))

    def test_rejects_4k_load_alignment(self):
        with self.assertRaisesRegex(ValueError, "LOAD segment"):
            validator.validate_elf("4k.so", elf(load(0, 0x1000, alignment=4096)))

    def test_rejects_non_arm64_binary(self):
        data = elf(load(0, 0x1000))
        struct.pack_into("<H", data, 18, 62)
        with self.assertRaisesRegex(ValueError, "expected ARM64"):
            validator.validate_elf("x64.so", data)


if __name__ == "__main__":
    unittest.main()
