<?php
/** Update the known synthetic grade used in the closed-loop sync demonstration. */
if (PHP_SAPI !== 'cli') { http_response_code(404); exit(1); }
define('CLI_SCRIPT', true);
$root = getenv('UTAIA_LMS_ROOT');
$grade = isset($argv[1]) && is_numeric($argv[1]) ? (float)$argv[1] : -1;
if (!$root || $grade < 0 || $grade > 10) { fwrite(STDERR, "Seleccione una nota ficticia entre 0 y 10.\n"); exit(1); }
require $root . '/config.php';
if ($CFG->wwwroot !== 'http://127.0.0.1:8080') { fwrite(STDERR, "Instancia de laboratorio requerida.\n"); exit(1); }
$CFG->noemailever = true;
require_once $CFG->libdir . '/gradelib.php';
require_once $CFG->dirroot . '/mod/assign/locallib.php';
\core\session\manager::set_user(get_admin());
$course = $DB->get_record('course',['shortname'=>'LAB-AGIL'],'*',MUST_EXIST);
$learner = $DB->get_record('user',['username'=>'lab-est-1','mnethostid'=>$CFG->mnet_localhost_id],'*',MUST_EXIST);
$instance = $DB->get_record('assign',['course'=>$course->id,'name'=>'Historias de usuario'],'*',MUST_EXIST);
$module = get_coursemodule_from_instance('assign',$instance->id,$course->id,false,MUST_EXIST);
$assignment = new assign(context_module::instance($module->id),$module,$course);
$record = $assignment->get_user_grade($learner->id,true);
$record->grade = $grade;
if (!$assignment->update_grade($record)) {
    fwrite(STDERR, "Moodle no guardó la calificación ficticia.\n");
    exit(1);
}
grade_regrade_final_grades($course->id);
$item = grade_item::fetch(['courseid'=>$course->id,'itemtype'=>'mod','itemmodule'=>'assign','iteminstance'=>$instance->id,'itemnumber'=>0]);
$published = $item ? grade_grade::fetch(['itemid'=>$item->id,'userid'=>$learner->id]) : false;
if (!$published || $published->finalgrade === null || abs((float)$published->finalgrade - $grade) > 0.001) {
    fwrite(STDERR, "El libro de calificaciones de Moodle no publicó la nota ficticia.\n");
    exit(1);
}
echo "Cambio registrado en el laboratorio Moodle.\n";
