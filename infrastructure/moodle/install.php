<?php
if (PHP_SAPI !== 'cli') { http_response_code(404); exit(1); }
$root = getenv('UTAIA_LMS_ROOT');
$password = getenv('UTAIA_LMS_ADMIN_PASSWORD');
if (!$root || strlen($password ?: '') < 12) { fwrite(STDERR, "Falta la configuración del laboratorio.\n"); exit(1); }
$argv = [$root . '/admin/cli/install_database.php', '--agree-license', '--lang=en',
    '--adminuser=admin', '--adminpass=' . $password, '--adminemail=admin@utaia.demo',
    '--fullname=Moodle de laboratorio UTAIA', '--shortname=UTAIA Lab'];
$_SERVER['argv'] = $argv;
$argc = count($argv);
$_SERVER['argc'] = $argc;
require $argv[0];
