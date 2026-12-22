package ru.firedrop.app;

import java.lang.reflect.Method;
import java.nio.ByteBuffer;
import java.util.Arrays;

/**
 * Assert-based self-tests for the pure logic that decides where received files
 * are saved and which update is offered. Run by build.ps1 on the JVM right
 * after compilation; every function under test is static and side-effect free,
 * so no Android runtime is needed. The sources live outside app/java on purpose
 * so they never reach the APK.
 */
public final class SelfTest {
    private static int checks;

    public static void main(String[] args) throws Exception {
        safeRelative();
        leafAndDirectory();
        versions();
        checksums();
        chunkMath();
        luminance();

        System.out.println("SELF-TEST OK (" + checks + " checks)");
    }

    private static void check(boolean condition, String what) {
        checks++;
        if (!condition) throw new AssertionError("FAILED: " + what);
    }

    private static void safeRelative() {
        check("".equals(Store.safeRelative(null)), "null path");
        check("".equals(Store.safeRelative("///")), "empty path");
        check("a/b.txt".equals(Store.safeRelative("a\\b.txt")), "backslash becomes slash");
        check("etc/passwd".equals(Store.safeRelative("../../etc/passwd")), "traversal stripped");
        check("a_b.txt".equals(Store.safeRelative("a\u0001b.txt")), "control char replaced");
        check("a/b.txt".equals(Store.safeRelative("./a//b.txt")), "dots and empty parts skipped");

        StringBuilder deepDirs = new StringBuilder();
        for (int i = 1; i <= 15; i++) deepDirs.append("d").append(i).append("/");
        String deep = Store.safeRelative(deepDirs + "f.txt");
        check(deep.endsWith("/f.txt"), "leaf survives a very deep path");
        check(deep.split("/").length <= 12, "depth cap kept");

        String truncated = Store.safeRelative(repeat("n", 200) + ".txt");
        check(!truncated.isEmpty() && truncated.length() <= 120,
                "over-long leaf truncated, not dropped");

        String prefix = repeat("p", 115);
        check(!Store.safeRelative(prefix + "/a.txt").equals(Store.safeRelative(prefix + "/b.txt")),
                "long paths with the same prefix stay distinct");
    }

    private static void leafAndDirectory() {
        check("c.txt".equals(Store.leafOf("a/b/c.txt")), "leaf of nested path");
        check("x".equals(Store.leafOf("x")), "leaf of bare name");
        check("a/b".equals(Store.directoryOf("a/b/c.txt")), "directory of nested path");
        check("".equals(Store.directoryOf("x")), "directory of bare name");
    }

    private static void versions() throws Exception {
        check(GitHubUpdate.isNewer("v1.2.8", "1.2.7"), "patch bump is newer");
        check(GitHubUpdate.isNewer("1.3", "1.2.9"), "minor bump is newer");
        check(GitHubUpdate.isNewer("v1.2.3.4", "1.2.3"), "4th segment counts");
        check(!GitHubUpdate.isNewer("1.2.7", "1.2.7"), "same version is not newer");
        check(!GitHubUpdate.isNewer("1.2.6", "1.2.7"), "older is not newer");
        check(!GitHubUpdate.isNewer("garbage", "1.2.7"), "unparseable is not newer");

        Method normalize = GitHubUpdate.class.getDeclaredMethod("normalizeVersion", String.class);
        normalize.setAccessible(true);
        check("1.2.7".equals(normalize.invoke(null, "v1.2.7")), "3-part tag keeps 3 parts");
        check("1.2.3.4".equals(normalize.invoke(null, "v1.2.3.4")), "4-part tag keeps 4 parts");
        check("1.2.0".equals(normalize.invoke(null, "v1.2")), "2-part tag pads to 3");
    }

    private static void checksums() {
        String hex = repeat("ab", 32);
        String sums = "aaa  FireDrop-1.2.7.apk\r\n" + hex + "  *FireDrop-1.2.7.apk\n*other.txt\n";
        check(hex.equals(GitHubUpdate.findChecksum(sums, "FireDrop-1.2.7.apk")),
                "checksum found");
        check(GitHubUpdate.findChecksum(sums, "FireDrop-9.9.9.apk") == null,
                "missing asset returns null");
        check(GitHubUpdate.findChecksum(repeat("z", 64) + "  FireDrop-1.2.7.apk",
                "FireDrop-1.2.7.apk") == null, "non-hex digest rejected");
    }

    private static void chunkMath() throws Exception {
        Method expected = ReceiverServer.class.getDeclaredMethod(
                "expectedChunkLength", long.class, long.class);
        expected.setAccessible(true);
        long chunk = ReceiverServer.CHUNK_SIZE;
        check(length(expected, 100L, 0L) == 100L, "small file is one chunk");
        check(length(expected, chunk * 2 + 5, chunk) == chunk, "full chunk");
        check(length(expected, chunk * 2 + 5, chunk * 2) == 5, "last partial chunk");
        check(length(expected, -1L, 0L) == -1, "negative size rejected");
        check(length(expected, 100L, 100L) == -1, "offset at size rejected");
        check(length(expected, 100L, 3L) == -1, "unaligned offset rejected");
        check(length(expected, 0L, 0L) == -1, "empty file rejected");
    }

    private static void luminance() {
        // Tight plane: one byte per pixel, no row padding — copied verbatim.
        byte[] tight = {1, 2, 3, 4, 5, 6};
        check(Arrays.equals(tight, ScannerActivity.luminancePlane(
                ByteBuffer.wrap(tight), 3, 1, 3, 2)), "tight plane copied verbatim");

        // Padded rows: rowStride > width — only the first width bytes of each row count.
        byte[] padded = {1, 2, 3, 0, 0, 0, 0, 4, 5, 6, 0, 0, 0, 0};
        check(Arrays.equals(new byte[]{1, 2, 3, 4, 5, 6}, ScannerActivity.luminancePlane(
                ByteBuffer.wrap(padded), 7, 1, 3, 2)), "row padding skipped");

        // pixelStride > 1: every pixelStride-th byte is one pixel.
        byte[] interleaved = {7, 80, 8, 81, 9, 82};
        check(Arrays.equals(new byte[]{7, 8, 9}, ScannerActivity.luminancePlane(
                ByteBuffer.wrap(interleaved), 6, 2, 3, 1)), "pixelStride 2 samples every second byte");

        // Truncated buffer: must not throw; the result keeps the full width*height shape.
        byte[] out = ScannerActivity.luminancePlane(ByteBuffer.wrap(new byte[]{1, 2}), 10, 1, 5, 2);
        check(out.length == 10, "truncated buffer does not crash");
    }

    private static long length(Method method, long size, long offset) throws Exception {
        return (Long) method.invoke(null, size, offset);
    }

    private static String repeat(String value, int times) {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < times; i++) builder.append(value);
        return builder.toString();
    }
}