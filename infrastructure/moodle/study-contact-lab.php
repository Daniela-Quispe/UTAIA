<?php
/** Allow the existing read-only Moodle token to see addresses in the two synthetic courses. */
if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit(1);
}
define('CLI_SCRIPT', true);
$root = getenv('UTAIA_LMS_ROOT');
if (!$root) {
    throw new RuntimeException('Falta la ruta del laboratorio.');
}
require $root . '/config.php';
if ($CFG->wwwroot !== 'http://127.0.0.1:8080' || $CFG->dbname !== 'moodlev2' ||
        $CFG->dbhost !== '127.0.0.1' || (int)($CFG->dboptions['dbport'] ?? 0) !== 33308) {
    throw new RuntimeException('Se requiere el Moodle ficticio de UTAIA.');
}
\core\session\manager::set_user(get_admin());
$role = $DB->get_record('role', ['shortname' => 'utaiareader'], 'id', MUST_EXIST);
$reader = $DB->get_record('user', ['username' => 'utaia-api', 'mnethostid' => $CFG->mnet_localhost_id], 'id', MUST_EXIST);
$identityfields = explode(',', (string)get_config('core', 'showuseridentity'));
$capability = in_array('email', $identityfields, true) ? 'moodle/site:viewuseridentity' : 'moodle/course:useremail';
$transaction = $DB->start_delegated_transaction();
foreach (['LAB-AGIL', 'LAB-ARQ'] as $code) {
    $course = $DB->get_record('course', ['shortname' => $code], 'id', MUST_EXIST);
    $context = context_course::instance($course->id);
    if (!$DB->record_exists('role_assignments', ['roleid' => $role->id, 'contextid' => $context->id, 'userid' => $reader->id])) {
        throw new RuntimeException('El lector autorizado no está matriculado en ' . $code . '.');
    }
    assign_capability($capability, CAP_ALLOW, $role->id, $context->id);
}
$transaction->allow_commit();
echo "Lectura de correo habilitada únicamente para el lector en los dos cursos ficticios.\n";
