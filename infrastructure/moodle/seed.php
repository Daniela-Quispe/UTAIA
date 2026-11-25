<?php
if (PHP_SAPI !== 'cli') { http_response_code(404); exit(1); }
define('CLI_SCRIPT', true);
$root = getenv('UTAIA_LMS_ROOT');
$secretFile = getenv('UTAIA_LMS_TOKEN_PATH');
if (!$root || !$secretFile) { fwrite(STDERR, "Falta la configuración del laboratorio.\n"); exit(1); }
require $root . '/config.php';
$CFG->noemailever = true;
set_exception_handler(static function (Throwable $error): void {
    $details = property_exists($error, 'debuginfo') ? strtok((string)$error->debuginfo, "\r\n") : $error->getMessage();
    fwrite(STDERR, get_class($error) . ': ' . substr(preg_replace('/[[:cntrl:]]/', ' ', $details ?: ''), 0, 240) . PHP_EOL);
    foreach (array_slice($error->getTrace(), 0, 8) as $frame) {
        if (isset($frame['file'], $frame['line'])) fwrite(STDERR, basename($frame['file']) . ':' . $frame['line'] . PHP_EOL);
    }
    exit(1);
});
require_once $CFG->dirroot . '/course/lib.php';
require_once $CFG->dirroot . '/course/modlib.php';
require_once $CFG->dirroot . '/user/lib.php';
require_once $CFG->libdir . '/gdlib.php';
require_once $CFG->libdir . '/gradelib.php';
require_once $CFG->libdir . '/completionlib.php';
require_once $CFG->libdir . '/externallib.php';
require_once $CFG->dirroot . '/mod/assign/locallib.php';
require_once $CFG->dirroot . '/enrol/manual/locallib.php';
\core\session\manager::set_user(get_admin());
set_config('enablewebservices', 1);
set_config('webserviceprotocols', 'rest');
set_config('enablecompletion', 1);

function learner(string $key, string $first, string $last): object {
    global $DB, $CFG;
    $local = (int)($CFG->mnet_localhost_id ?? 1);
    if ($u = $DB->get_record('user', ['username'=>$key,'mnethostid'=>$local])) return $u;
    if ($prior = $DB->get_record('user', ['username'=>$key,'mnethostid'=>0])) {
        $prior->mnethostid = $local;
        $DB->set_field('user','mnethostid',$local,['id'=>$prior->id]);
        return $prior;
    }
    $id = user_create_user((object)[
        'username'=>$key, 'firstname'=>$first, 'lastname'=>$last, 'email'=>$key.'@utaia.demo', 'idnumber'=>strtoupper($key),
        'auth'=>'manual', 'confirmed'=>1, 'maildisplay'=>0, 'lang'=>'en', 'mnethostid'=>$local,
        'password'=>'Ata!'.bin2hex(random_bytes(18)), 'city'=>'Ambato', 'country'=>'EC'
    ]);
    return $DB->get_record('user', ['id'=>$id], '*', MUST_EXIST);
}
$reader = learner('utaia-api','Servicio','UTAIA');
$teacher = learner('docente-lab','Elena','Vega');
$students = [];
foreach ([['Ana','Luna'],['Emilio','Prado'],['Sofía','Naranjo'],['Ariel','Soto'],['Valentina','Vera'],['Nicolás','Aguilar']] as $i=>$n) {
    $u = learner('lab-est-'.($i+1), $n[0], $n[1]);
    if (!$u->picture) {
        $img = imagecreatetruecolor(112,112);
        $bg = imagecolorallocate($img, 141 + $i*12, 33 + $i*9, 46 + $i*5);
        imagefill($img,0,0,$bg);
        $gold = imagecolorallocate($img,249,213,100);
        imagefilledellipse($img,56,41,33,33,$gold);
        imagefilledellipse($img,56,96,63,57,$gold);
        $temp=tempnam(make_temp_directory('utaia'), 'pic');
        imagepng($img,$temp); imagedestroy($img);
        $picture=process_new_icon(context_user::instance($u->id),'user','icon',0,$temp);
        unlink($temp);
        if ($picture) $DB->set_field('user','picture',$picture,['id'=>$u->id]);
    }
    $students[] = $u;
}

$system = context_system::instance();
$role = $DB->get_record('role',['shortname'=>'utaiarest']);
if (!$role) {
    $rid=create_role('UTAIA REST','utaiarest','Permiso para usar el protocolo REST de Moodle.');
    set_role_contextlevels($rid,[CONTEXT_SYSTEM]);
    assign_capability('webservice/rest:use', CAP_ALLOW, $rid, $system->id);
    role_assign($rid,$reader->id,$system->id);
}
$studentRole = $DB->get_field('role','id',['shortname'=>'student'],MUST_EXIST);
$teacherRole = $DB->get_field('role','id',['shortname'=>'editingteacher'],MUST_EXIST);
$readRole = $DB->get_record('role',['shortname'=>'utaiareader']);
if (!$readRole) {
    $id = create_role('UTAIA lectura académica','utaiareader','Rol de extracción de solo lectura limitado a cursos del laboratorio.');
    set_role_contextlevels($id,[CONTEXT_COURSE]);
    foreach (['moodle/course:view','moodle/course:viewparticipants','moodle/course:isincompletionreports',
        'moodle/user:viewdetails','moodle/grade:viewall','moodle/grade:view','gradereport/user:view',
        'report/progress:view','mod/assign:view','mod/assign:grade','mod/page:view','mod/quiz:view',
        'mod/quiz:viewreports'] as $cap) {
        if (get_capability_info($cap)) assign_capability($cap,CAP_ALLOW,$id,$system->id);
    }
    $readRole = $DB->get_record('role',['id'=>$id],'*',MUST_EXIST);
}
$catid = $DB->get_field('course_categories','id',['parent'=>0],IGNORE_MULTIPLE);
$enrol = enrol_get_plugin('manual');
$now = time();
foreach (['LAB-AGIL'=>'Metodologías Ágiles · Laboratorio','LAB-ARQ'=>'Arquitectura de Software · Laboratorio'] as $code=>$name) {
    $existing = $DB->get_record('course',['shortname'=>$code]);
    $course = $existing ?: create_course((object)['fullname'=>$name,'shortname'=>$code,'category'=>$catid,
        'startdate'=>$now-60*86400,'enddate'=>$now+60*86400,'enablecompletion'=>1,'numsections'=>3]);
    $instance = $DB->get_record('enrol',['courseid'=>$course->id,'enrol'=>'manual'],'*',IGNORE_MULTIPLE);
    if (!$instance) {
        $enrol->add_instance($course);
        $instance = $DB->get_record('enrol',['courseid'=>$course->id,'enrol'=>'manual'],'*',MUST_EXIST);
    }
    $enrol->enrol_user($instance,$reader->id,$readRole->id);
    $enrol->enrol_user($instance,$teacher->id,$teacherRole);
    foreach ($students as $u) $enrol->enrol_user($instance,$u->id,$studentRole);
    $moduleid = $DB->get_field('modules','id',['name'=>'assign'],MUST_EXIST);
    $assignments = ['Historias de usuario','Práctica Scrum','Planificación del sprint','Retrospectiva'];
    foreach ($assignments as $index=>$label) {
        $max = $index%2===0 ? 10 : 20;
        $due = $now-(30-$index*8)*86400;
        if ($DB->record_exists('assign',['course'=>$course->id,'name'=>$label])) continue;
        $sampleTransaction=$DB->start_delegated_transaction();
        $module = add_moduleinfo((object)[
            'modulename'=>'assign','module'=>$moduleid,'section'=>1,'course'=>$course->id,'name'=>$label,
            'intro'=>'Actividad ficticia del laboratorio UTAIA.','introformat'=>FORMAT_PLAIN,
            'visible'=>1,'visibleoncoursepage'=>1,'groupmode'=>0,'groupingid'=>0,'grade'=>$max,'teamsubmission'=>0,
            'submissiondrafts'=>0,'requiresubmissionstatement'=>0,'sendnotifications'=>0,'sendlatenotifications'=>0,
            'sendstudentnotifications'=>0,'requireallteammemberssubmit'=>0,'blindmarking'=>0,'markingworkflow'=>0,'markingallocation'=>0,'duedate'=>$due,
            'allowsubmissionsfromdate'=>$due-14*86400,'cutoffdate'=>0,'gradingduedate'=>0,
            'assignsubmission_onlinetext_enabled'=>0,'assignsubmission_file_enabled'=>0,'assignfeedback_comments_enabled'=>0,
            'completion'=>COMPLETION_TRACKING_MANUAL,'completionview'=>0,
        ],$course);
        $cm = get_coursemodule_from_id('assign',$module->coursemodule,0,false,MUST_EXIST);
        $assignment = new assign(context_module::instance($cm->id),$cm,$course);
        $completion = new completion_info($course);
        $grades=[];
        foreach ($students as $i=>$u) {
            $absent = ($i===2 && $index>=1) || ($i===3 && $index===2);
            $ungraded = $i===1 && $index===3;
            if (!$absent) {
                $submission=$assignment->get_user_submission($u->id,true);
                $DB->update_record('assign_submission',(object)['id'=>$submission->id,'status'=>ASSIGN_SUBMISSION_STATUS_SUBMITTED,
                    'timemodified'=>$due-86400]);
                if (!$ungraded) $completion->update_state($cm,COMPLETION_COMPLETE,$u->id);
            }
            if (!$absent&&!$ungraded) {
                $grade = $i===0 && $index===0 ? 0 : ($i===4 && $index===3 ? $max*.41 : $max*(.70+(($i+$index)%5)*.055));
                $grades[$u->id]=(object)['userid'=>$u->id,'rawgrade'=>$grade,'dategraded'=>$due+3600];
            }
        }
        grade_update('mod/assign',$course->id,'mod','assign',$module->instance,0,$grades,
            ['itemname'=>$label,'gradetype'=>GRADE_TYPE_VALUE,'grademin'=>0,'grademax'=>$max]);
        $sampleTransaction->allow_commit();
    }
    $moduleid=$DB->get_field('modules','id',['name'=>'quiz'],MUST_EXIST);
    if (!$DB->record_exists('quiz',['course'=>$course->id,'name'=>'Cuestionario de conceptos'])) add_moduleinfo((object)['modulename'=>'quiz','module'=>$moduleid,'section'=>2,'course'=>$course->id,
        'name'=>'Cuestionario de conceptos','intro'=>'Evaluación ficticia.','introformat'=>FORMAT_PLAIN,'visible'=>1,
        'visibleoncoursepage'=>1,'groupmode'=>0,'groupingid'=>0,'grade'=>10,'sumgrades'=>0,'attempts'=>2,
        'timeopen'=>$now-86400,'timeclose'=>$now+14*86400,'timelimit'=>0,'preferredbehaviour'=>'deferredfeedback','quizpassword'=>'',
        'questionsperpage'=>1,'grademethod'=>1,'completion'=>COMPLETION_TRACKING_NONE],$course);
}

$service = $DB->get_record('external_services',['shortname'=>'utaia_ro']);
if (!$service) {
    $id=$DB->insert_record('external_services',(object)['name'=>'UTAIA lectura académica','shortname'=>'utaia_ro',
        'enabled'=>1,'restrictedusers'=>1,'downloadfiles'=>1,'uploadfiles'=>0,'timecreated'=>time()]);
    $service=$DB->get_record('external_services',['id'=>$id],'*',MUST_EXIST);
    foreach (['core_webservice_get_site_info','core_course_get_courses','core_course_get_categories','core_course_get_contents',
              'core_enrol_get_enrolled_users','gradereport_user_get_grade_items','core_completion_get_activities_completion_status',
              'mod_assign_get_assignments','mod_assign_get_submissions','mod_quiz_get_quizzes_by_courses'] as $fn) {
        if (!$DB->record_exists('external_functions',['name'=>$fn])) throw new RuntimeException("Función ausente: $fn");
        $DB->insert_record('external_services_functions',(object)['externalserviceid'=>$id,'functionname'=>$fn]);
    }
}
if (!$DB->record_exists('external_services_users',['externalserviceid'=>$service->id,'userid'=>$reader->id])) {
    $DB->insert_record('external_services_users',(object)['externalserviceid'=>$service->id,'userid'=>$reader->id,'timecreated'=>time()]);
}
if (!is_file($secretFile)) {
    $token=external_generate_token(EXTERNAL_TOKEN_PERMANENT,$service,$reader->id,$system,0,'127.0.0.1');
    file_put_contents($secretFile,$token);
}
echo "Laboratorio preparado con matrícula, actividades, avatares y un servicio REST restringido.\n";
