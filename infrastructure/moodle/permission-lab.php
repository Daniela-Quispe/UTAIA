<?php
/** Restrict only the known synthetic course while testing partial synchronization. */
if (PHP_SAPI !== 'cli') { http_response_code(404); exit(1); }
define('CLI_SCRIPT', true);
$root=getenv('UTAIA_LMS_ROOT');
$operation=$argv[1] ?? '';
if (!$root || !in_array($operation,['restrict','restore'],true)) exit(1);
require $root.'/config.php';
if ($CFG->wwwroot !== 'http://127.0.0.1:8080') exit(1);
\core\session\manager::set_user(get_admin());
$course=$DB->get_record('course',['shortname'=>'LAB-ARQ'],'*',MUST_EXIST);
$context=context_course::instance($course->id);
$role=$DB->get_record('role',['shortname'=>'utaiareader'],'*',MUST_EXIST);
if ($operation === 'restrict') {
    assign_capability('moodle/course:viewparticipants',CAP_PROHIBIT,$role->id,$context->id,true);
} else {
    unassign_capability('moodle/course:viewparticipants',$role->id,$context->id);
}
echo "Alcance sintético de matrícula actualizado.\n";
