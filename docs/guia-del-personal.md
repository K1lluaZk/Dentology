# Guía del personal — Dentology (piloto 0.9)

Guía de capacitación para el personal de la clínica. Está en español porque es para los usuarios; el resto de la
documentación técnica está en inglés (ver `docs/decisions.md`, Sprint 8).

Cada rol ve solo lo que le toca. Si un botón de esta guía no aparece, es porque tu rol no lo tiene.

| Rol | Menú |
|---|---|
| Recepción | Inicio, Agenda, Sala de espera, Pacientes, Caja |
| Dentista | Inicio, Agenda, Sala de espera, Atención, Pacientes |
| Asistente | Inicio, Agenda, Sala de espera, Atención (solo lectura), Pacientes |
| Administrador | Todo, más Configuración e Importar pacientes |

---

## 1. Entrar y salir

1. Abre la dirección de Dentology en el navegador y escribe tu correo y contraseña.
2. Arriba a la derecha está tu nombre y **Cerrar sesión**. Cierra sesión al terminar el turno, sobre todo en
   computadoras compartidas.
3. Si la sesión vence, el sistema te devuelve a la pantalla de entrada; vuelve a entrar y sigue donde estabas.

---

## 2. Un día en la clínica (resumen)

```
Agenda ─► Sala de espera ─► Atención (nota clínica) ─► Caja ─► Cierre de caja
 cita      llegada y sillón    el dentista cierra la nota   cobro    al final del turno
```

| Momento | Quién | Pantalla | Qué hace |
|---|---|---|---|
| Al abrir | Recepción | **Caja** | Abre el turno con el fondo inicial |
| Antes de la cita | Recepción | **Agenda** | Agenda o confirma la cita |
| Llega el paciente | Recepción | **Sala de espera** | Registrar llegada (o llegada sin cita) |
| Pasa al sillón | Recepción o asistente | **Sala de espera** | Pasar a atención → |
| En el sillón | Dentista | **Atención** | Escribe la nota, agrega procedimientos, cierra la nota |
| Sale el paciente | Recepción | **Caja** | Registrar pago (total o abono) y recibo |
| Al cerrar | Recepción | **Caja → Cierre de caja** | Cuenta el efectivo y confirma el cierre |

Los cambios se ven al instante en todas las pantallas (agenda, sala de espera y atención): no hace falta recargar.
El punto verde **En vivo** indica que la pantalla está recibiendo cambios.

---

## 3. Recepción

### 3.1 Pacientes

- **Buscar:** por nombre (en cualquier orden, sin importar acentos), cédula o teléfono.
- **Nuevo paciente:** nombre, apellidos y teléfono son obligatorios. La cédula es opcional (menores, extranjeros),
  pero si se escribe debe tener 11 dígitos y no puede repetirse: el sistema avisa y enlaza al expediente existente.
- **Alertas médicas** (alergias, enfermedades): cualquiera puede registrarlas; se muestran en rojo en la ficha y
  en la nota clínica. Solo el dentista puede desactivarlas.

### 3.2 Agenda

- Cada columna es un sillón. Haz clic en un espacio libre o usa **+ Nueva cita**.
- La agenda no deja agendar dos citas a la vez para el mismo dentista o sillón, ni fuera del horario del dentista.
- En el panel de la cita: **Confirmar**, **Mover**, **Cancelar cita…** (pide el motivo), **No asistió**.
- **Bloquear horario:** para mantenimiento, reuniones, etc.
- Una cita **Por cobrar** muestra el botón **Registrar pago**, que lleva a la Caja con esos cargos marcados.

### 3.3 Sala de espera

- **Próximas citas → Registrar llegada** cuando el paciente llega. Empieza el contador de espera.
- **Llegada sin cita:** botón **+ Registrar llegada**; busca al paciente y elige *Sin cita previa*.
- **Asignar / Asignar sillón:** si falta el dentista o el sillón.
- **Pasar a atención →** cuando el paciente entra al sillón.

### 3.4 Caja: cobrar

1. **Caja → Abrir turno** con el efectivo que hay en tu caja (fondo inicial). **Cada cajero abre su propio turno**:
   los cobros van al turno de quien cobra. Sin turno abierto no se puede cobrar.
2. En **Por cobrar** aparecen los pacientes con saldo. Pulsa **Cobrar →**.
3. Marca los cargos que cubre el pago. El monto se llena con el total; bájalo para un **abono parcial**: la cita
   queda *Completada* y el resto queda como saldo del paciente.
4. Elige **Efectivo**, **Tarjeta** (pide número de aprobación) o **Transferencia** (pide referencia).
5. Con **Imprimir recibo al registrar** marcado se descarga el recibo PDF (RC-000001…). También se puede volver
   a descargar desde **Pagos del turno**.

6. **Con factura (NCF):** marca **Emitir factura con comprobante fiscal (NCF)** y elige el tipo de comprobante:
   - **Consumo (B02):** para el paciente común. No pide RNC.
   - **Crédito fiscal (B01), Régimen especial (B14) o Gubernamental (B15):** pide el nombre o razón social y el
     **RNC (9 dígitos) o cédula (11 dígitos)** del cliente.

   Al registrar se descargan el recibo y la factura. El NCF aparece en **Pagos del turno** y en la cuenta del
   paciente.
7. Si el paciente pide la factura después, en su cuenta (**Cobrar →**) usa **Emitir factura de cargos pagados**.
   Un cargo solo puede estar en una factura válida.

> El recibo (RC-…) **no es un comprobante fiscal**; la factura con NCF sí lo es.
> Si sale "No hay una secuencia NCF vigente para ese comprobante", avisa al administrador: debe cargar un rango nuevo.

**Anular un pago (solo administrador).** Si un pago se registró mal, el administrador pulsa **Anular** en
**Pagos del turno**, escribe el motivo (obligatorio) y confirma. El pago queda marcado *Anulado*, no cuenta en el
cierre y los cargos vuelven a quedar pendientes. Solo se puede anular mientras el turno está abierto. **Anular el
pago no anula su factura:** si también hay que anularla, el administrador pulsa **Anular** en la factura (el NCF no
se vuelve a usar).

### 3.5 Caja: cierre del turno

1. **Caja → Cierre de caja →**.
2. Revisa los cobros por método. **Efectivo esperado** = fondo inicial + cobros en efectivo.
3. Cuenta el efectivo y escríbelo en **Efectivo contado**. Si hay diferencia (sobra o falta), escribe la
   explicación en **Observaciones**: es obligatoria.
4. **Confirmar cierre**. Después del cierre no se puede cobrar ni anular en ese turno; el cierre queda a tu nombre.
5. **Reporte de cierre (PDF)** descarga el reporte del turno: cobros por método, arqueo, pagos, anulados y facturas con el
   rango de NCF usado, con líneas de firma. **Imprimir resumen** imprime la pantalla.

Los pagos anulados aparecen aparte (**Cobros anulados**) y no cuentan en el efectivo esperado. Solo tú (o un administrador) puedes cerrar
tu turno. En **Caja**, la tabla **Otros turnos abiertos** muestra los turnos de los demás cajeros; el administrador
puede abrirlos con **Cerrar turno** (por ejemplo, si alguien se fue sin cerrar).

### 3.6 Presupuestos (planes de tratamiento)

El dentista prepara el plan; recepción lo presenta al paciente y registra lo que aprueba.

1. En la ficha del paciente, **Planes de tratamiento** muestra sus planes con el estado (*Por aprobar*,
   *Aprobado*, *Aprobado en parte*, *Completado*, *No aprobado*, *Anulado*), el total y el **avance** ("2 de 4
   realizados · 50%"). Pulsa el plan.
2. **Descargar presupuesto** descarga el PDF (PT-00001…) para imprimirlo o enviarlo. Incluye precios en RD$,
   vigencia de 30 días y líneas de firma. **No incluye la cobertura de la ARS.**
3. En **Presentar al paciente**, deja marcado lo que el paciente aprueba y desmarca lo que no. Abajo se ve el
   total elegido. Escribe una nota si hace falta ("el resto en enero").
4. **Aprueba todo** (o **Aprueba n de m** si desmarcaste algo) → confirma. Lo no marcado queda *No aprobado*.
   **No lo aprueba** registra que el paciente no aceptó el plan.
5. Después de decidir, el plan ya no cambia, ni sus precios aunque cambie el catálogo. El PDF muestra lo aprobado.
6. A medida que el dentista hace los procedimientos, el plan los marca **Realizado** con la fecha y el avance sube.
   Cuando todo lo aprobado está hecho, el plan pasa a *Completado*. Lo hecho del plan se cobra al **precio
   aprobado**, no al precio actual del catálogo.

---

## 4. Dentista

### 4.1 Atención

- **Atención** muestra tus pacientes en el sillón y los ya atendidos hoy. Pulsa **Abrir nota →**.
- La nota tiene: motivo de consulta, hallazgos y tratamiento realizado. Las alertas médicas del paciente salen
  arriba en rojo.
- **+ Agregar procedimiento:** elige del catálogo (agrupado por categoría). Lo que pide depende de cómo se cobra:
  - *Por unidad* (consulta, radiografía, limpieza): pieza opcional y cantidad.
  - *Por pieza* (extracción, endodoncia, corona): la pieza es obligatoria; una línea por pieza.
  - *Por superficie* (resinas): la pieza y las superficies tratadas: **M** mesial, **O** oclusal / incisal,
    **D** distal, **V** vestibular, **L** lingual / palatino. Se cobra cada superficie (MOD = 3).
  - Las piezas usan notación FDI: 11–48 (permanentes) y 51–85 (temporales).
  - El precio es el de la sede de la cita y queda fijo en la nota: un cambio de precio posterior no la cambia.
- **Sin cargo:** para revisiones de cortesía. La cita pasa directo a *Completada* y no va a Caja.
- **Guardar borrador** en cualquier momento. **Salir sin cerrar** guarda y vuelve a la lista.
- **Plan de tratamiento:** si el paciente tiene un plan aprobado, la nota muestra lo que falta por hacer, con el
  avance. Pulsa **Hecho hoy** en lo que hiciste: entra a los procedimientos con la marca del plan (PT-00001) y al
  **precio aprobado**. Para deshacerlo, **Quitar** en la tabla. Lo que hagas fuera del plan se agrega con
  **+ Agregar procedimiento** como siempre.
- **Cerrar nota → Sí, cerrar nota:** la nota queda firmada, se crean los cargos y la cita pasa a *Por cobrar*.
  Los procedimientos del plan quedan *Realizados* y el avance del plan se actualiza en ese momento. Si mientras
  tanto el plan se anuló o ese procedimiento se hizo en otra cita, sale un aviso: quítalo de la nota y vuelve a
  cerrar.

### 4.2 Correcciones

Una nota cerrada **no se edita**. Para corregir o agregar algo usa **+ Agregar adenda**: queda con tu nombre y
la hora. La **Evolución clínica** de la ficha del paciente muestra todas las notas y adendas.

### 4.3 Odontograma

Se abre desde la ficha del paciente (**Abrir odontograma**) o desde la nota de la cita en **Atención**; desde la
nota, la versión queda ligada a esa cita y **Volver** regresa a la nota. Funciona bien en tableta.

- **Rojo = hallazgo** (por tratar). **Azul = realizado.** Símbolos: X ausente o extracción, círculo corona, línea
  hacia la raíz endodoncia, IMP implante, zigzag fractura, * otro.
- Elige la **dentición**: Permanente, Temporal o Mixta (las dos). Las marcas de dientes que no se ven se conservan.
- **Toca un diente** (o su número) para ver sus marcas. Toca sus **superficies** en el dibujo para elegirlas
  (M, O, D, V, L, como en los procedimientos).
- **Agregar marca:** elige la condición (caries, obturación, sellante, fractura, corona, endodoncia, implante,
  ausente, extracción, otro). El estado se propone solo (caries → hallazgo, obturación → realizado) y se puede
  cambiar. Caries, obturación y sellante piden superficies; corona, endodoncia, implante, ausente y extracción son
  del diente completo. Un diente **ausente** no lleva otras marcas.
- **Guardar versión** guarda todo el odontograma como una versión nueva, con una nota opcional ("qué cambió").
  Nunca se sobrescribe: las versiones anteriores quedan en **Versión**, y **Ver al día** muestra el odontograma
  como estaba en una fecha. Las versiones anteriores son solo de lectura.
- Si otra persona guardó antes que tú, sale un aviso: pulsa **Cargar la versión más reciente** y repite tus cambios.
- **Descargar PDF** imprime la versión que estás viendo, con la lista de marcas.

### 4.4 Plan de tratamiento

Se crea desde la ficha del paciente (**Planes de tratamiento → Nuevo plan**) o desde el odontograma
(**Crear plan de tratamiento**). Primero marca los hallazgos en el odontograma y guarda la versión.

- **Hallazgos del odontograma** (a la derecha, o abajo en tableta vertical): cada hallazgo rojo muestra los
  procedimientos que lo tratan. **Un toque** en **+ RES-01** (por ejemplo) lo agrega con su pieza y superficies a
  la fase elegida en **Agregar a**. El hallazgo pasa a **✓ En el plan**. **Otro procedimiento…** abre el
  formulario para elegir otro.
- **+ Agregar procedimiento** en cada fase agrega cualquier procedimiento del catálogo (mismas reglas que en la
  nota: pieza, superficies, cantidad).
- **Fases:** **+ Agregar fase** y ponle nombre (Urgencia, Restauradora, Prótesis…). Cada procedimiento tiene un
  selector para moverlo de fase y **Quitar**. Una fase vacía se puede borrar. Hasta 10 fases.
- Los precios son los de la sede del plan y se actualizan cada vez que guardas mientras el plan está *Por aprobar*.
- **Guardar plan.** Si otra persona lo guardó antes, sale un aviso para cargar la versión más reciente.
- Cuando el paciente decide (lo registra recepción, o tú mismo en **Presentar al paciente**), el plan ya no se
  edita. Si el plan cambia, **Anular plan…** (con el motivo) y crea uno nuevo.
- Los procedimientos que trata cada hallazgo se configuran en el catálogo (§6.1).
- El plan aprobado se va cumpliendo desde la nota clínica de cada cita (**Hecho hoy**, §4.1). El plan muestra el
  avance, qué se hizo y cuándo, y el total realizado.

---

## 5. Asistente

- Ve la agenda, la sala de espera y las notas clínicas (sin poder editarlas). También ve el odontograma y su
  historial, y descarga el PDF, pero no lo cambia (igual que el administrador).
- Ve los planes de tratamiento y descarga el presupuesto, pero no los crea ni registra la aprobación.
- Puede registrar alertas médicas y pasar pacientes a atención.

---

## 6. Administrador

### 6.1 Configuración

- **Sillones:** agregar, ordenar y desactivar (un sillón desactivado desaparece de la agenda sin perder historial).
- **Horarios de los dentistas:** franjas por día y sede. Sin horario, se puede agendar a cualquier hora.
- **Catálogo de procedimientos:** código, nombre, categoría, cómo se cobra (por unidad, por pieza o por superficie)
  y precio base en RD$. Si la clínica tiene más de una sede, cada sede puede tener su propio precio (vacío = precio
  base). En **Trata hallazgos del odontograma** marca las condiciones del odontograma que resuelve el procedimiento (caries
  → resina, endodoncia → endodoncia…): así aparece como sugerencia de un toque en el plan de tratamiento. Usa el buscador y el filtro de categoría para encontrar un procedimiento. **Revisa los precios de ejemplo**
  antes de empezar a usar el sistema con pacientes reales. Un procedimiento se desactiva, nunca se borra.

- **Comprobantes fiscales** (enlace en el encabezado de **Configuración**):
  1. Escribe el **RNC de la clínica**. Sin él no se puede emitir ninguna factura.
  2. Carga cada rango de NCF autorizado por la DGII: tipo, desde, hasta y fecha de vencimiento. Dos rangos del
     mismo tipo no pueden compartir números.
  3. La tabla muestra cuántos quedan y el próximo NCF. Avisa cuando quedan pocos o el rango vence en 30 días o
     menos: pide uno nuevo a tiempo. Un rango vencido o agotado se **retira**; nunca se borra.

  > Confirma con el contador de la clínica que los servicios se facturan **exentos de ITBIS** antes de cargar
  > rangos reales.

### 6.2 Importar pacientes (una sola vez, al empezar)

1. **Pacientes → Importar pacientes**. Acepta Excel (.xlsx, .xls) o CSV, hasta 5,000 pacientes y 5 MB.
2. La primera fila debe tener los títulos. Obligatorias: **Nombre** y **Apellidos** (o **Nombre completo**) y
   **Teléfono**. Opcionales: Cédula, Fecha de nacimiento, Sexo, Correo, Dirección, ARS, Póliza, Contacto de
   emergencia, Parentesco, Teléfono de emergencia. **Descargar plantilla** trae un ejemplo.
3. El sistema revisa el archivo **sin guardar nada** y muestra:
   - **Listos para importar**,
   - **Con errores** (con el motivo de cada fila: teléfono inválido, fecha inválida, ARS que no existe…),
   - **Ya existen** (misma cédula, o mismo nombre y teléfono).
4. **Importar N pacientes** crea solo los listos, con expedientes consecutivos. Corrige las filas con error en el
   archivo y vuelve a importarlo: los ya importados aparecerán como *Ya existen* y no se duplican.

Consejos:
- Fechas como día/mes/año (14/03/1992) o como fecha de Excel.
- Si Excel quitó los ceros a la izquierda de la cédula, el sistema los repone.
- La ARS debe existir con el mismo nombre en el sistema; "Privado", "Ninguno" o vacío = sin seguro.

### 6.3 Usuarios y roles (Administración)

El administrador tiene **todos los permisos**: puede hacer todo lo que hacen los demás roles (cobrar, anular,
escribir notas clínicas y odontogramas, crear planes, cerrar cualquier turno). Lo que hace queda registrado a su
nombre.

En el menú, **Administración** abre la pantalla de usuarios y roles:

- **Tarjetas de arriba:** cuántas personas activas hay en cada rol. Toca una para ver solo ese rol.
- **Nuevo usuario:** correo, nombre, rol, sede (vacío = todas) y contraseña inicial (mínimo 8 caracteres, con letras
  y números). Entrégale la contraseña en persona.
- **Editar:** cambia nombre, rol o sede, o desmarca **Cuenta activa** para que ya no pueda entrar (su historial se
  conserva; nunca se borra). No puedes cambiar tu propio rol ni desactivarte.
- **Restablecer contraseña:** pone una contraseña nueva, **desbloquea** la cuenta (estado *Bloqueado* tras varios
  intentos fallidos) y cierra su sesión en todos sus dispositivos.
- **Roles y permisos:** la tabla de qué puede hacer cada rol. Para cambiar lo que puede hacer una persona, cambia su
  rol.

Las ARS todavía se crean desde el equipo técnico.

---

## 7. Problemas frecuentes

| Mensaje o situación | Qué hacer |
|---|---|
| Al agendar sale "El dentista ya tiene otra cita en ese horario", "El sillón ya está ocupado…", "Ese horario está bloqueado" o "…fuera del horario de trabajo del dentista" | Elige otra hora, otro sillón u otro dentista; los bloqueos y horarios los cambia el administrador en **Configuración**. |
| No aparece **Registrar llegada** | La cita es de otro día, o ya llegó (mira la pestaña *En sala de espera*). |
| "No tienes un turno de caja abierto en esta sede." | Abre el turno en **Caja** antes de cobrar. |
| "El monto supera el saldo de los cargos seleccionados" | Marca más cargos o baja el monto. |
| "Explica la diferencia en las observaciones antes de cerrar" | El efectivo contado no coincide: escribe el motivo. |
| Un pago se registró mal | Avisa al administrador **antes de cerrar el turno**: él lo anula con un motivo. |
| "No hay una secuencia NCF vigente para ese comprobante" | El administrador debe cargar un rango nuevo en **Comprobantes fiscales**. |
| "Falta el RNC de la clínica" | El administrador debe escribirlo en **Comprobantes fiscales**. |
| "Solo el cajero del turno o un administrador puede cerrarlo" | Cada cajero cierra su propio turno. |
| La pantalla no se actualiza sola | Si el punto **En vivo** no está verde, recarga la página (F5). |

---

## 8. Plan de capacitación del piloto

| Sesión | Quién | Duración | Práctica guiada |
|---|---|:-:|---|
| 1 | Administrador | 1 h | Configurar sillones, horarios y precios; importar la lista de pacientes |
| 2 | Recepción | 1.5 h | Pacientes, agenda, sala de espera; abrir turno, cobro total y abono; cierre con y sin diferencia |
| 3 | Dentistas y asistentes | 1 h | Atención, nota clínica, procedimientos, "Sin cargo", cierre de nota y adendas |
| 4 | Todos | 1 h | Simulacro del día completo con pacientes de prueba (sección 9) |

Usar los usuarios de demostración en una copia de prueba, nunca con pacientes reales.

---

## 9. Verificación en la clínica (criterio de aceptación del piloto)

Marcar cada paso en el simulacro de la sesión 4:

- [ ] Recepción agenda una cita para un paciente de prueba.
- [ ] Recepción registra la llegada; el dentista ve el cambio en su pantalla sin recargar.
- [ ] Recepción pasa al paciente a atención.
- [ ] El dentista escribe la nota, agrega un procedimiento y la cierra; la cita queda *Por cobrar*.
- [ ] Recepción cobra un abono parcial y descarga el recibo PDF; la cita queda *Completada* con saldo.
- [ ] Recepción cobra el resto con tarjeta (con número de aprobación).
- [ ] Recepción cierra la caja y la diferencia es RD$ 0.00.
