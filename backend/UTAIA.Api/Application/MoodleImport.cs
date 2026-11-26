using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed class MoodleImport(MoodleClient moodle, AcademicDb academic, MoodleDb db, AlertEngine alerts, AuditTrail audit, StudyPrivacy privacy)
{
    public object Public(MoodSettings? c) => new
    {
        url = c?.Url, name = c?.Name, version = c?.Version, configured = !string.IsNullOrEmpty(c?.ProtectedToken),
        status = c?.Status ?? "Sin configurar", checkedAt = c?.Checked, intervalMinutes = c?.IntervalMinutes ?? 0,
        functions = c == null ? [] : Json.Read<string[]>(c.Functions) ?? [],
        required = MoodleClient.Required, optional = MoodleClient.Academic
    };

    public async Task<MoodSettings> Settings(CancellationToken ct) =>
        await db.Settings.FindAsync([1], ct) ?? throw new ApiError(409, "Configura Moodle antes de iniciar una sincronización.");

    public async Task<MoodSettings> Save(string? url, string? token, int? interval, CancellationToken ct)
    {
        var site = moodle.ValidateUrl(url);
        var value = await db.Settings.FindAsync([1], ct);
        if (interval is not null && interval != 0 && interval is < 15 or > 10080)
            throw new ApiError(400, "La frecuencia debe ser de 15 a 10080 minutos o cero para desactivar.");
        if (value == null || value.Url != site)
        {
            if (string.IsNullOrWhiteSpace(token)) throw new ApiError(400, "Introduce el token para esta instancia.");
        }
        if (value == null) { value = new MoodSettings(); db.Settings.Add(value); }
        if (value.Url != site || !string.IsNullOrWhiteSpace(token))
        {
            value.Name = value.Version = "";
            value.Functions = "[]";
            value.Status = "Por verificar";
            value.Checked = null;
        }
        value.Url = site;
        if (!string.IsNullOrWhiteSpace(token)) value.ProtectedToken = moodle.Protect(ApiText.Required(token, 254, "El token"));
        if (interval.HasValue) value.IntervalMinutes = interval.Value;
        await db.SaveChangesAsync(ct);
        return value;
    }

    public async Task<(MoodSettings Settings, string Message, bool Valid)> Verify(CancellationToken ct)
    {
        var config = await Settings(ct);
        try
        {
            var site = await moodle.Call(config, MoodleClient.Required[0], ct);
            config.Name = MoodleJson.Clean(site.Text("sitename"), 160);
            var release = site.Text("release");
            config.Version = MoodleJson.Clean(release == "" ? site.Text("version") : release, 100);
            var advertised = site.Array("functions").Select(x => x.Text("name")).ToHashSet(StringComparer.Ordinal);
            config.Functions = Json.Write(MoodleClient.Required.Concat(MoodleClient.Academic).Where(advertised.Contains).ToArray());
            var missing = MoodleClient.Required.Where(x => !advertised.Contains(x)).ToArray();
            if (missing.Length != 0) throw new MoodleFailure("Al servicio le faltan permisos: " + string.Join(", ", missing));
            await moodle.Call(config, MoodleClient.Required[1], ct);
            config.Status = "Conectado";
            return (config, $"Conexión verificada con {config.Name}.", true);
        }
        catch (MoodleFailure ex)
        {
            config.Status = "Sin conexión";
            return (config, ex.Message, false);
        }
        finally
        {
            config.Checked = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    private static bool Warned(JsonElement j) => j.Array("warnings").Length > 0;
    internal static string ReadRubric(JsonElement area)
    {
        var rubric=area.Array("definitions").FirstOrDefault(d=>d.Text("method")=="rubric"&&d.Int("status")==20);
        var lines=rubric.Prop("rubric").Array("rubric_criteria").Select(c=>
        {
            var criterion=MoodleJson.Clean(c.Text("description"),280);
            var levels=c.Array("levels").Select(l=>MoodleJson.Clean(l.Text("definition"),160))
                .Where(x=>x.Length>0).Take(5);
            return string.Join(" · ",new[]{criterion}.Concat(levels).Where(x=>x.Length>0));
        }).Where(x=>x.Length>0).Take(12);
        return MoodleJson.Clean(string.Join(" | ",lines),2400);
    }

    public async Task Execute(SyncRun run, CancellationToken ct)
    {
        var errors = new List<string>();
        int changedCourses = 0;
        run.Status = "En curso";
        run.Stage = "Consultando Moodle";
        await db.SaveChangesAsync(ct);
        try
        {
            var config = await Settings(ct);
            var site = await moodle.Call(config, MoodleClient.Required[0], ct);
            var capabilities = site.Array("functions").Select(x => x.Text("name")).ToHashSet(StringComparer.Ordinal);
            var target = run.CourseId.HasValue ? await academic.Courses.FindAsync([run.CourseId.Value], ct) : null;
            if (run.CourseId.HasValue && (target == null || target.Demo || target.Origin != config.Url))
                throw new MoodleFailure("El curso no corresponde a la instancia Moodle configurada.");
            var data = await moodle.Call(config, MoodleClient.Required[1], ct,
                target == null ? [] : [("options[ids][0]", target.MoodleId)]);
            if (data.ValueKind != JsonValueKind.Array) throw new MoodleFailure("Moodle no devolvió un listado de cursos.");
            var courses = data.Array().Where(x => x.Int("id") > 1 && x.Text("format") != "site").ToArray();
            if (target != null && courses.Length == 0) throw new MoodleFailure("El curso no está disponible con los permisos del token.");
            var categories = new Dictionary<int, string>();
            if (capabilities.Contains("core_course_get_categories"))
            {
                try
                {
                    categories = (await moodle.Call(config, "core_course_get_categories", ct)).Array()
                        .Where(x => x.Int("id") > 0).ToDictionary(x => x.Int("id"), x => MoodleJson.Clean(x.Text("name"), 150));
                }
                catch (MoodleFailure) { errors.Add("Categorías: no disponibles con esta configuración."); }
            }
            run.Total = courses.Length;
            await db.SaveChangesAsync(ct);
            foreach (var external in courses)
            {
                var id = external.Int("id");
                run.Stage = $"Importando curso Moodle #{id}";
                await db.SaveChangesAsync(ct);
                try
                {
                    var result = await ImportCourse(config, external, capabilities, categories, ct);
                    run.Created += result.Created ? 1 : 0;
                    run.Updated += !result.Created && (run.CourseId==null || result.Changed) ? 1 : 0;
                    run.Students += result.Students;
                    run.Grades += result.Grades;
                    if (result.Changed) changedCourses++;
                    errors.AddRange(result.Warnings.Select(x => $"Curso #{id}: {x}"));
                }
                catch (MoodleFailure ex)
                {
                    run.Skipped++;
                    errors.Add($"Curso #{id}: {ex.Message}");
                    academic.ChangeTracker.Clear();
                    var previous = await academic.Courses.SingleOrDefaultAsync(x => x.Origin == config.Url && x.MoodleId == id, ct);
                    if (previous != null)
                    {
                        previous.LastAttempt = DateTime.UtcNow;
                        previous.Partial = true;
                        previous.ImportWarnings = Json.Write(new[] { ex.Message });
                        await academic.SaveChangesAsync(ct);
                    }
                }
                finally
                {
                    academic.ChangeTracker.Clear();
                    run.Processed++;
                    run.Errors = Json.Write(errors.Take(100));
                    await db.SaveChangesAsync(ct);
                }
            }
            run.Status = errors.Count == 0 ? "Exitosa" : run.Processed > run.Skipped ? "Con errores" : "Fallida";
        }
        catch (Exception ex) when (ex is MoodleFailure or ApiError or DbUpdateException)
        {
            run.Status = "Fallida";
            errors.Add(ex is DbUpdateException ? "No se pudo registrar una actualización local." : ex.Message);
        }
        run.Errors = Json.Write(errors.Take(100));
        run.Finished = DateTime.UtcNow;
        run.Stage = run.Status == "Exitosa" && changedCourses == 0 && run.Processed > 0
            ? "Toda la información está actualizada" : "Finalizada";
        await db.SaveChangesAsync(ct);
        await audit.Record(run.AccountId, run.CourseId, "Sincronización", run.Status,
            $"Cursos nuevos: {run.Created}; actualizados: {run.Updated}; omitidos: {run.Skipped}; incidencias: {errors.Count}.",
            (long)(run.Finished.Value - run.Started).TotalMilliseconds, ct);
    }

    private async Task<(bool Created, bool Changed, int Students, int Grades, string[] Warnings)> ImportCourse(MoodSettings cfg, JsonElement remote,
        HashSet<string> capabilities, Dictionary<int, string> categories, CancellationToken ct)
    {
        var id = remote.Int("id");
        var raw = await moodle.Call(cfg, "core_enrol_get_enrolled_users", ct, ("courseid", id));
        if (raw.ValueKind != JsonValueKind.Array) throw new MoodleFailure("La matrícula no está disponible.");
        var people = raw.Array().Where(p => p.Int("id") > 0).GroupBy(p => p.Int("id")).Select(g => g.First()).ToArray();
        var warnings = new HashSet<string>();
        var snapshot = new Dictionary<string, Activity>();
        var keys = new Dictionary<int, string>();
        var rows = new Dictionary<(string Key, int Student), ActivityRecord>();
        var gradeItems = new Dictionary<int, GradebookItem>();
        var categoryTotals = new Dictionary<int, decimal>();
        var openings = new Dictionary<string, DateTime>();
        var start = remote.Date("startdate");
        var finish = remote.Date("enddate");

        async Task<JsonElement> Optional(string fn, string subject, params (string, object)[] args)
        {
            if (!capabilities.Contains(fn))
            {
                warnings.Add($"{subject}: función no habilitada.");
                return default;
            }
            try
            {
                var response = await moodle.Call(cfg, fn, ct, args);
                if (Warned(response)) warnings.Add($"{subject}: Moodle informó restricciones.");
                return response;
            }
            catch (MoodleFailure ex) { warnings.Add($"{subject}: {ex.Message}"); return default; }
        }

        var contents = await Optional("core_course_get_contents", "Contenidos", ("courseid", id));
        var gradeTree = capabilities.Contains("core_grades_get_grade_tree")
            ? await Optional("core_grades_get_grade_tree", "Libro de calificaciones", ("courseid", id)) : default;
        foreach (var m in contents.Array().SelectMany(x => x.Array("modules")))
        {
            var cmid = m.Int("id");
            if (cmid <= 0 || m.Prop("visible").ValueKind != JsonValueKind.Undefined && !m.Is("visible")) continue;
            if (m.Prop("uservisible").ValueKind != JsonValueKind.Undefined && !m.Is("uservisible")) continue;
            var key = $"mod:{cmid}";
            keys[cmid] = key;
            snapshot[key] = new Activity { RemoteKey = key, ModuleId = cmid, InstanceId = m.Int("instance"),
                Name = MoodleJson.Clean(m.Text("name"), 180), Type = MoodleJson.Clean(m.Text("modname"), 35),
                TrackCompletion = m.Int("completion") > 0, Description = MoodleJson.Clean(m.Text("description"),1200) };
        }

        var students = people.Where(p => p.Array("roles").Any(r => r.Text("shortname") == "student" ||
            r.Text("archetype") == "student" || r.Int("roleid") == 5)).ToArray();
        var teacherRows = people.Where(p => p.Array("roles").Any(r => r.Text("shortname") is "teacher" or "editingteacher"
            || r.Text("archetype") is "teacher" or "editingteacher")).ToArray();
        if (people.Length > 0 && people.All(p => p.Array("roles").Length == 0))
            throw new MoodleFailure("Moodle no entregó los roles de matrícula requeridos para identificar estudiantes.");

        if (snapshot.Values.Any(x => x.Type == "assign"))
        {
            var source = await Optional("mod_assign_get_assignments", "Fechas de tareas", ("courseids[0]", id));
            var assignments = source.Array("courses").SelectMany(x => x.Array("assignments")).ToArray();
            foreach (var assignment in assignments)
            {
                if (!keys.TryGetValue(assignment.Int("cmid"), out var key)) continue;
                snapshot[key].Due = assignment.Date("duedate");
                snapshot[key].Evaluated = assignment.Date("duedate");
                var intro=MoodleJson.Clean(assignment.Text("intro"),1200);
                if(intro.Length>0)snapshot[key].Description=intro;
                var files=assignment.Array("introattachments").Select(f=>MoodleJson.Clean(f.Text("filename"),140))
                    .Where(s=>s.Length>0).Distinct().Take(8).ToArray();
                if(files.Length>0)
                    snapshot[key].Description=MoodleJson.Clean(snapshot[key].Description+" Adjuntos de la consigna: "+string.Join(", ",files),1600);
                if (assignment.Date("allowsubmissionsfromdate") is { } opens) openings[key] = opens;
            }
            var chunks = assignments.Where(x => x.Int("id") > 0 && keys.ContainsKey(x.Int("cmid"))).Chunk(20);
            foreach (var chunk in chunks)
            {
                var args = chunk.Select((x, n) => ($"assignmentids[{n}]", (object)x.Int("id"))).ToArray();
                var sent = await Optional("mod_assign_get_submissions", "Entregas", args);
                foreach (var group in sent.Array("assignments"))
                {
                    var assignment = chunk.FirstOrDefault(a => a.Int("id") == group.Int("assignmentid"));
                    if (!keys.TryGetValue(assignment.Int("cmid"), out var key) || group.Prop("submissions").ValueKind != JsonValueKind.Array) continue;
                    var byUser = group.Array("submissions").Where(x => x.Int("userid") > 0)
                        .GroupBy(x => x.Int("userid")).ToDictionary(x => x.Key, x => x.OrderByDescending(z => z.Int("attemptnumber")).First());
                    foreach (var person in students)
                    {
                        var personId = person.Int("id");
                        var submission = byUser.GetValueOrDefault(personId);
                        var status = submission.Text("status");
                        var row = Row(key, personId);
                        row.Submitted = status == "submitted" ? true : (status is "new" or "draft" or "reopened" || (status == "" && !assignment.Is("teamsubmission"))) ? false : null;
                        row.SubmittedAt = row.Submitted == true ? submission.Date("timemodified") : null;
                    }
                }
            }
        }
        if(capabilities.Contains("core_grading_get_definitions"))
        {
            foreach(var batch in snapshot.Values.Where(a=>a.Type=="assign"&&a.ModuleId.HasValue).Select(a=>a.ModuleId!.Value).Chunk(20))
            {
                var args=batch.Select((id,index)=>($"cmids[{index}]",(object)id)).ToList();
                args.Add(("areaname","submissions"));
                args.Add(("activeonly",1));
                var definitions=await Optional("core_grading_get_definitions","Rúbricas de tareas",args.ToArray());
                foreach(var area in definitions.Array("areas"))
                    if(keys.TryGetValue(area.Int("cmid"),out var key))
                        snapshot[key].Rubric=ReadRubric(area);
            }
        }
        if (snapshot.Values.Any(x => x.Type == "quiz"))
        {
            var response = await Optional("mod_quiz_get_quizzes_by_courses", "Fechas de cuestionarios", ("courseids[0]", id));
            foreach (var quiz in response.Array("quizzes"))
                if (keys.TryGetValue(quiz.Int("coursemodule"), out var key))
                {
                    snapshot[key].Due = quiz.Date("timeclose");
                    var intro=MoodleJson.Clean(quiz.Text("intro"),1200);
                    if(intro.Length>0)snapshot[key].Description=intro;
                    if (quiz.Date("timeopen") is { } opens) openings[key] = opens;
                }
        }
        foreach (var student in students)
        {
            var studentId = student.Int("id");
            if (capabilities.Contains("gradereport_user_get_grade_items"))
            {
                var grades = await Optional("gradereport_user_get_grade_items", "Calificaciones", ("courseid", id), ("userid", studentId));
                foreach (var entry in grades.Array("usergrades").Where(x => x.Int("userid") == studentId).SelectMany(x => x.Array("gradeitems")))
                {
                    if (entry.Is("gradeishidden") || entry.Is("itemhidden")) continue;
                    var kind = entry.Text("itemtype");
                    var item = entry.Int("id");
                    if (item <= 0) continue;
                    if (kind == "category")
                    {
                        if (entry.Int("iteminstance") is var categoryId && categoryId > 0 && entry.Decimal("grademax") is { } categoryMax)
                            categoryTotals[categoryId] = Math.Max(categoryTotals.GetValueOrDefault(categoryId), categoryMax);
                        continue;
                    }
                    var grade = entry.Decimal("graderaw");
                    if (entry.Text("graderaw") != "" && grade is null)
                    {
                        warnings.Add($"Calificaciones: el ítem #{item} contiene un valor con formato no reconocido.");
                        continue;
                    }
                    var cm = entry.Int("cmid");
                    if (cm <= 0 && kind == "mod")
                        cm = snapshot.Values.FirstOrDefault(a => a.Type == entry.Text("itemmodule") && a.InstanceId == entry.Int("iteminstance"))?.ModuleId ?? 0;
                    string key = cm <= 0 ? $"grade:{item}" : keys.GetValueOrDefault(cm) ?? $"grade:{item}";
                    if (rows.TryGetValue((key,studentId), out var existing) && existing.GradeKnown) key = $"grade:{item}";
                    if (!snapshot.TryGetValue(key, out var activity))
                    {
                        activity = new Activity { RemoteKey = key, ModuleId = cm > 0 ? cm : null, Name = MoodleJson.Clean(entry.Text("itemname"),180),
                            Type = MoodleJson.Clean(entry.Text("itemmodule"),35), OfficialTotal = kind == "course" };
                        if (activity.Name == "") activity.Name = activity.OfficialTotal ? "Total oficial de Moodle" : $"Ítem {item}";
                        snapshot.Add(key, activity);
                    }
                    activity.Min = entry.Decimal("grademin") ?? 0;
                    activity.Max = entry.Decimal("grademax");
                    activity.ScaleType = entry.Int("gradetype") == 2 ? "qualitative" : "numeric";
                    var weight = entry.Decimal("weight");
                    activity.Weight = weight is >= 0 ? weight : null;
                    var bookWeight = entry.Decimal("weightraw");
                    // A missing or excluded grade can report a zero weight for that student.
                    var reportedWeight = bookWeight is > 0 ||
                        (bookWeight == 0 && grade.HasValue && entry.Text("status") is "" or "used")
                        ? bookWeight : null;
                    if (!gradeItems.TryGetValue(item, out var book))
                        gradeItems[item] = new(key, item, reportedWeight);
                    else if (reportedWeight.HasValue && (book.Weight == null || reportedWeight < book.Weight))
                        gradeItems[item] = book with { Weight = reportedWeight };
                    var row = Row(key, studentId);
                    row.GradeKnown = true;
                    row.Grade = grade;
                    row.Feedback = MoodleJson.Clean(entry.Text("feedback"),1500);
                    row.DisplayGrade = activity.ScaleType == "qualitative" && row.Grade.HasValue ? MoodleJson.Clean(entry.Text("gradeformatted"),100) : "";
                    row.GradedAt = entry.Date("gradedategraded");
                    if (activity.Evaluated == null || row.GradedAt < activity.Evaluated) activity.Evaluated = row.GradedAt ?? activity.Evaluated;
                }
            }
            else warnings.Add("Calificaciones: función no habilitada.");

            if (snapshot.Values.Any(x => x.TrackCompletion))
            {
                var completion = await Optional("core_completion_get_activities_completion_status", "Finalización",
                    ("courseid",id), ("userid",studentId));
                foreach (var c in completion.Array("statuses"))
                    if (keys.TryGetValue(c.Int("cmid"), out var key) && c.Int("state") is >= 0 and <= 3 &&
                        c.Prop("state").ValueKind is JsonValueKind.Number or JsonValueKind.String)
                    {
                        snapshot[key].TrackCompletion = true;
                        if (c.Prop("uservisible").ValueKind == JsonValueKind.Undefined || c.Is("uservisible"))
                            Row(key,studentId).Complete = c.Int("state") > 0;
                    }
            }
        }
        var timestamp = DateTime.UtcNow;
        await using var transaction = await academic.Database.BeginTransactionAsync(ct);
        var course = await academic.Courses.SingleOrDefaultAsync(c => c.Origin == cfg.Url && c.MoodleId == id, ct);
        var created = course == null;
        if (course == null)
        {
            course = new Course { MoodleId = id, Origin = cfg.Url, MoodleBase = cfg.Url };
            academic.Courses.Add(course);
        }
        course.Name = MoodleJson.Clean(remote.Text("fullname"),200);
        course.Code = MoodleJson.Clean(remote.Text("shortname"),60);
        course.Category = categories.GetValueOrDefault(remote.Int("categoryid")) ?? "";
        course.Starts = start;
        course.Ends = finish;
        var oldPeriod = course.ImportedPeriod;
        course.ImportedPeriod = start.HasValue ? finish.HasValue ? $"{start:MM/yyyy} – {finish:MM/yyyy}" : $"{start:MM/yyyy}" : "";
        if (course.Period == "" || course.Period == oldPeriod) course.Period = course.ImportedPeriod;
        course.Synced = timestamp;
        course.LastAttempt = timestamp;
        course.Partial = warnings.Count != 0;
        course.ImportWarnings = Json.Write(warnings.Order().ToArray());
        await academic.SaveChangesAsync(ct);

        var externalIds = students.Select(p => p.Int("id")).ToArray();
        var studentsDb = await academic.Students.Where(s => s.Origin == cfg.Url && externalIds.Contains(s.MoodleId))
            .ToDictionaryAsync(s => s.MoodleId, ct);
        foreach (var person in students)
        {
            var personId = person.Int("id");
            if (!studentsDb.TryGetValue(personId, out var student))
            {
                student = new Student { MoodleId = personId, Origin = cfg.Url };
                studentsDb.Add(personId, student);
                academic.Students.Add(student);
            }
            student.Name = MoodleJson.Clean(person.Text("fullname"),200);
            student.AcademicCode = MoodleJson.Clean(person.Text("idnumber"),100);
            student.PhotoPath = MoodleClient.PhotoPath(cfg.Url, person.Text("profileimageurl"));
        }
        await academic.SaveChangesAsync(ct);
        var enrollment = await academic.Enrollments.Where(x => x.CourseId == course.Id).ToDictionaryAsync(x => x.StudentId,ct);
        var currentStudents = studentsDb.Values.Select(x => x.Id).ToHashSet();
        foreach (var previous in enrollment.Values) previous.Active = currentStudents.Contains(previous.StudentId);
        foreach (var student in studentsDb.Values.Where(s => !enrollment.ContainsKey(s.Id)))
            academic.Enrollments.Add(new Enrollment { CourseId = course.Id, StudentId = student.Id });
        var contacts=await academic.StudentContacts.Where(x=>x.CourseId==course.Id).ToDictionaryAsync(x=>x.StudentId,ct);
        var contactsChanged=false;
        foreach(var person in students)
        {
            var studentId=studentsDb[person.Int("id")].Id;
            var address=StudyPrivacy.NormalizeAddress(person.Text("email"));
            if(contacts.TryGetValue(studentId,out var contact))
            {
                if(privacy.ReadAddress(contact.ProtectedAddress)==address)continue;
                contact.ProtectedAddress=address.Length>0?privacy.ProtectAddress(address):"";
            }
            else
            {
                if(address.Length==0)continue;
                academic.StudentContacts.Add(new StudentContact {CourseId=course.Id,StudentId=studentId,ProtectedAddress=privacy.ProtectAddress(address)});
            }
            contactsChanged=true;
        }
        var oldTeachers = await academic.ImportedTeachers.Where(x => x.CourseId == course.Id).ToDictionaryAsync(x => x.MoodleId, ct);
        var currentTeachers = teacherRows.Select(t => t.Int("id")).ToHashSet();
        academic.ImportedTeachers.RemoveRange(oldTeachers.Values.Where(t => !currentTeachers.Contains(t.MoodleId)));
        foreach (var teacher in teacherRows)
        {
            var mid = teacher.Int("id");
            if (oldTeachers.TryGetValue(mid,out var stored)) stored.Name = MoodleJson.Clean(teacher.Text("fullname"),180);
            else academic.ImportedTeachers.Add(new ImportedTeacher { CourseId = course.Id, MoodleId = mid, Name = MoodleJson.Clean(teacher.Text("fullname"),180) });
        }
        var storedItems = await academic.Activities.Where(x => x.CourseId == course.Id).ToDictionaryAsync(x => x.RemoteKey, ct);
        var saved = await academic.Evaluations.FindAsync([course.Id], ct);
        if (saved == null)
        {
            saved = new EvaluationSchema { CourseId = course.Id };
            academic.Evaluations.Add(saved);
        }
        if (gradeTree.ValueKind == JsonValueKind.Object && (!course.Partial || saved.Layout == "[]" && categoryTotals.Count != 0))
        {
            var layout = Evaluation.ReadTree(gradeTree, gradeItems, categoryTotals, openings);
            if (layout.Length != 0 || !course.Partial) saved.Layout = Json.Write(layout);
        }
        var payload = Json.Write(new { course.Name, course.Code, course.Category, course.Starts, course.Ends, saved.Layout,
            students=studentsDb.Values.OrderBy(s => s.MoodleId).Select(s => new { s.MoodleId,s.Name,s.AcademicCode,s.PhotoPath }),
            teachers=teacherRows.OrderBy(t => t.Int("id")).Select(t => new { id=t.Int("id"),name=t.Text("fullname") }),
            items=snapshot.OrderBy(x => x.Key).Select(x => x.Value),
            grades=rows.OrderBy(x => x.Key.Key).ThenBy(x => x.Key.Student).Select(x => new { x.Key.Key,x.Key.Student,record=x.Value }) });
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        bool changed = saved.Fingerprint != fingerprint || contactsChanged;
        if (!course.Partial) saved.Fingerprint = fingerprint;
        if (warnings.Count == 0)
            foreach (var item in storedItems.Values.Where(x => !snapshot.ContainsKey(x.RemoteKey))) item.Available = false;
        foreach (var (key, item) in snapshot)
        {
            item.CourseId = course.Id;
            if (storedItems.TryGetValue(key, out var stored))
            {
                item.Id = stored.Id;
                if (course.Partial && item.Max == null) { item.Max = stored.Max; item.Min = stored.Min; item.ScaleType = stored.ScaleType; item.Weight = stored.Weight; }
                if (course.Partial)
                {
                    item.Due ??= stored.Due;
                    item.Evaluated ??= stored.Evaluated;
                    if(item.Description.Length==0)item.Description=stored.Description;
                    if(item.Rubric.Length==0)item.Rubric=stored.Rubric;
                }
                academic.Entry(stored).CurrentValues.SetValues(item);
            }
            else { academic.Activities.Add(item); storedItems.Add(key, item); }
        }
        await academic.SaveChangesAsync(ct);
        var storedRows = await academic.Records.Where(x => x.CourseId == course.Id).ToDictionaryAsync(x => (x.ActivityId,x.StudentId),ct);
        foreach (var (pair, record) in rows)
        {
            record.CourseId = course.Id;
            record.ActivityId = storedItems[pair.Key].Id;
            record.StudentId = studentsDb[pair.Student].Id;
            if (storedRows.TryGetValue((record.ActivityId,record.StudentId),out var stored))
            {
                if (!record.GradeKnown && course.Partial)
                { record.Grade = stored.Grade; record.DisplayGrade = stored.DisplayGrade; record.GradeKnown = stored.GradeKnown; record.GradedAt = stored.GradedAt; record.Feedback = stored.Feedback; }
                if (course.Partial) { record.Complete ??= stored.Complete; if (!record.Submitted.HasValue) { record.Submitted = stored.Submitted; record.SubmittedAt = stored.SubmittedAt; } }
                academic.Entry(stored).CurrentValues.SetValues(record);
                storedRows.Remove((record.ActivityId,record.StudentId));
            }
            else academic.Records.Add(record);
        }
        if (!course.Partial) academic.Records.RemoveRange(storedRows.Values.Where(r => currentStudents.Contains(r.StudentId)));
        await academic.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        try { await alerts.Evaluate(course, ct); }
        catch (DbUpdateException) { warnings.Add("Las alertas requieren una nueva evaluación."); }
        return (created, changed, students.Length, rows.Count(x => x.Value.Grade is not null), warnings.Order().ToArray());

        ActivityRecord Row(string key, int student)
        {
            if (!rows.TryGetValue((key,student), out var current)) rows[(key,student)] = current = new();
            return current;
        }
    }
}

public sealed class SyncWorker(IServiceScopeFactory scope, ILogger<SyncWorker> logger) : BackgroundService
{
    public static readonly SemaphoreSlim Queue = new(1);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await using var opened = scope.CreateAsyncScope();
            var services = opened.ServiceProvider;
            var db = services.GetRequiredService<MoodleDb>();
            try
            {
                SyncRun? pending;
                await Queue.WaitAsync(stoppingToken);
                try
                {
                    pending = await db.Runs.Where(x => x.Status == "En cola").OrderBy(x => x.Started).FirstOrDefaultAsync(stoppingToken);
                    if (pending == null && await db.Settings.FindAsync([1], stoppingToken) is { IntervalMinutes: > 0, Status: "Conectado" } settings)
                    {
                        var boundary = DateTime.UtcNow.AddMinutes(-settings.IntervalMinutes);
                        if (!await db.Runs.AnyAsync(x => x.Started >= boundary, stoppingToken))
                        {
                            pending = new SyncRun();
                            db.Runs.Add(pending);
                            await db.SaveChangesAsync(stoppingToken);
                        }
                    }
                }
                finally { Queue.Release(); }
                if (pending != null) await services.GetRequiredService<MoodleImport>().Execute(pending, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("No se completó una tarea de sincronización ({ErrorType})", ex.GetType().Name);
                db.ChangeTracker.Clear();
                await db.Runs.Where(x => x.Status == "En curso").ExecuteUpdateAsync(x => x
                    .SetProperty(v => v.Status, "Fallida").SetProperty(v => v.Stage, "Interrumpida")
                    .SetProperty(v => v.Errors, "[\"Error interno de sincronización.\"]").SetProperty(v => v.Finished, DateTime.UtcNow), stoppingToken);
            }
        }
    }
}
