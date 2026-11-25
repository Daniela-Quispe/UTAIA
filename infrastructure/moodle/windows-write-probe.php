<?php
/**
 * Some restricted Windows execution tokens report false from PHP's access
 * metadata check even when file I/O is available. Verify the actual operation.
 * Load only in the local Moodle distribution when this discrepancy is detected.
 */
function utaia_windows_is_writable(string $path): bool {
    if (is_writable($path)) return true;
    if (!is_dir($path)) {
        if (!is_file($path) || is_link($path)) return false;
        $file = @fopen($path, 'r+b');
        if ($file === false) return false;
        fclose($file);
        return true;
    }
    $probe = rtrim($path, '/\\') . DIRECTORY_SEPARATOR . '.utaia-write-' . bin2hex(random_bytes(12));
    $file = @fopen($probe, 'x+b');
    if ($file === false) return false;
    fclose($file);
    return @unlink($probe);
}

function utaia_windows_is_readable(string $path): bool {
    if (is_readable($path)) return true;
    if (is_dir($path)) {
        $directory=@opendir($path);
        if ($directory === false) return false;
        closedir($directory);
        return true;
    }
    if (!is_file($path)) return false;
    $file=@fopen($path,'rb');
    if ($file === false) return false;
    fclose($file);
    return true;
}
