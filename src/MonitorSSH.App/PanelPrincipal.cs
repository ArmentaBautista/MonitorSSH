using System.Diagnostics;
using System.Drawing;
using System.Media;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using MonitorSSH.Core.Configuracion;
using MonitorSSH.Core.Modelos;
using MonitorSSH.Core.Monitoreo;
using MonitorSSH.Core.Utilidades;

namespace MonitorSSH.App;

/// <summary>Ventana principal con panel de eventos, detalle y icono de bandeja con alertas.</summary>
internal sealed class PanelPrincipal : Form
{
    private static readonly Color ColorFondo = Color.FromArgb(11, 18, 32);
    private static readonly Color ColorFondoPanel = Color.FromArgb(15, 23, 42);
    private static readonly Color ColorTarjeta = Color.FromArgb(17, 28, 46);
    private static readonly Color ColorRejilla = Color.FromArgb(9, 15, 27);
    private static readonly Color ColorTexto = Color.FromArgb(226, 232, 240);
    private static readonly Color ColorTextoSecundario = Color.FromArgb(148, 163, 184);
    private static readonly Color ColorAzul = Color.FromArgb(56, 189, 248);
    private static readonly Color ColorAmarillo = Color.FromArgb(251, 191, 36);
    private static readonly Color ColorRojo = Color.FromArgb(248, 113, 113);
    private static readonly Color ColorVerde = Color.FromArgb(74, 222, 128);

    private const int MaximoEventosMemoria = 5000;
    private const int MaximoFilasRejilla = 2000;
    private const int MaximoGuionDetalle = 20000;

    private readonly ConfiguracionMonitor _configuracion;
    private readonly string _rutaConfiguracion;
    private readonly string? _advertenciaConfiguracion;
    private readonly MotorMonitor _motor;
    private readonly List<EventoMonitor> _eventos = new();
    private readonly Icon _icono;

    private NotifyIcon _iconoBandeja = null!;
    private ContextMenuStrip _menuBandeja = null!;
    private ToolStripMenuItem _itemPausar = null!;
    private System.Windows.Forms.Timer _temporizadorResumen = null!;

    private DataGridView _rejilla = null!;
    private TextBox _detalle = null!;
    private Label _etiquetaEstado = null!;
    private Label _etiquetaContadorEventos = null!;
    private Label _etiquetaContadorAlertas = null!;
    private Label _etiquetaContadorPowerShell = null!;
    private Label _etiquetaContadorSsh = null!;
    private Label _etiquetaRegistroEventos = null!;
    private Label _etiquetaDiagnostico = null!;
    private Label _etiquetaRutaLogs = null!;
    private ComboBox _filtroCategoria = null!;
    private CheckBox _casillaSoloAlertas = null!;
    private Button _botonPausar = null!;
    private ToolTip _toolTip = null!;

    private int _contadorEventos;
    private int _contadorAlertas;
    private int _contadorPowerShell;
    private int _contadorSsh;
    private int _alertasSuprimidas;
    private DateTime _ultimaNotificacion = DateTime.MinValue;
    private bool _pausado;
    private bool _saliendo;
    private bool _motorIniciado;
    private bool _avisoBandejaMostrado;
    private bool _reconstruyendoRejilla;

    public PanelPrincipal(ResultadoCargaConfiguracion resultado)
    {
        _configuracion = resultado.Configuracion;
        _rutaConfiguracion = resultado.RutaConfiguracion;
        _advertenciaConfiguracion = resultado.Advertencia;
        _motor = new MotorMonitor(_configuracion);
        _icono = CargarIcono();

        Text = "MonitorSSH";
        Icon = _icono;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1000, 650);
        Size = new Size(1260, 800);
        BackColor = ColorFondo;
        ForeColor = ColorTexto;
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;

        _toolTip = new ToolTip();
        ConstruirInterfaz();
        CrearBandeja();
        ConfigurarEventosMotor();

        _temporizadorResumen = new System.Windows.Forms.Timer { Interval = 1000 };
        _temporizadorResumen.Tick += TemporizadorResumen_Tick;

        _botonPausar.Click += (_, _) => AlternarPausa();
        _filtroCategoria.SelectedIndexChanged += (_, _) => ReconstruirRejilla();
        _casillaSoloAlertas.CheckedChanged += (_, _) => ReconstruirRejilla();
        _rejilla.SelectionChanged += (_, _) => MostrarDetalleSeleccionado();
    }

    private static Icon CargarIcono()
    {
        try
        {
            using Stream? flujo = Assembly.GetExecutingAssembly().GetManifestResourceStream("MonitorSSH.app.ico");
            if (flujo is not null) return new Icon(flujo);
        }
        catch
        {
            // Se usa el icono genérico si el recurso no está disponible.
        }
        return SystemIcons.Application;
    }

    private void ConstruirInterfaz()
    {
        var raiz = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = ColorFondo,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        raiz.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 90f));
        raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 78f));
        raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 54f));
        raiz.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        raiz.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        Controls.Add(raiz);

        raiz.Controls.Add(CrearEncabezado(), 0, 0);
        raiz.Controls.Add(CrearTarjetas(), 0, 1);
        raiz.Controls.Add(CrearBarraHerramientas(), 0, 2);
        raiz.Controls.Add(CrearContenido(), 0, 3);
        raiz.Controls.Add(CrearBarraEstado(), 0, 4);
    }

    private Control CrearEncabezado()
    {
        var encabezado = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ColorFondoPanel,
            Padding = new Padding(24, 12, 24, 10),
            Margin = Padding.Empty
        };
        encabezado.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        encabezado.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var panelTitulos = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        var titulo = new Label
        {
            Text = "MonitorSSH",
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 19f, FontStyle.Bold),
            Location = new Point(0, 0)
        };
        var subtitulo = new Label
        {
            Text = "Monitoreo de ejecución de PowerShell y tráfico SSH saliente",
            AutoSize = true,
            ForeColor = ColorTextoSecundario,
            Font = new Font("Segoe UI", 9.5f),
            Location = new Point(2, 40)
        };
        panelTitulos.Controls.Add(titulo);
        panelTitulos.Controls.Add(subtitulo);

        var panelEstado = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 8, 0, 0),
            Padding = Padding.Empty
        };
        _etiquetaEstado = new Label
        {
            Text = "● ACTIVO",
            AutoSize = true,
            ForeColor = ColorVerde,
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            Margin = Padding.Empty
        };
        var etiquetaBandeja = new Label
        {
            Text = "Se minimiza a la bandeja del sistema",
            AutoSize = true,
            ForeColor = ColorTextoSecundario,
            Font = new Font("Segoe UI", 8f),
            Margin = new Padding(0, 3, 0, 0)
        };
        panelEstado.Controls.Add(_etiquetaEstado);
        panelEstado.Controls.Add(etiquetaBandeja);

        encabezado.Controls.Add(panelTitulos, 0, 0);
        encabezado.Controls.Add(panelEstado, 1, 0);
        return encabezado;
    }

    private Control CrearTarjetas()
    {
        var contenedor = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = ColorFondo,
            Padding = new Padding(24, 8, 24, 8),
            Margin = Padding.Empty
        };

        _etiquetaContadorEventos = CrearTarjeta(contenedor, "Eventos");
        _etiquetaContadorAlertas = CrearTarjeta(contenedor, "Alertas");
        _etiquetaContadorPowerShell = CrearTarjeta(contenedor, "PowerShell");
        _etiquetaContadorSsh = CrearTarjeta(contenedor, "SSH");
        return contenedor;
    }

    private static Label CrearTarjeta(FlowLayoutPanel contenedor, string titulo)
    {
        var tarjeta = new Panel
        {
            Width = 172,
            Height = 60,
            BackColor = ColorTarjeta,
            Margin = new Padding(0, 0, 12, 0)
        };
        var etiquetaTitulo = new Label
        {
            Text = titulo.ToUpperInvariant(),
            AutoSize = true,
            ForeColor = ColorTextoSecundario,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Location = new Point(14, 9)
        };
        var etiquetaValor = new Label
        {
            Text = "0",
            AutoSize = true,
            ForeColor = ColorTexto,
            Font = new Font("Segoe UI", 17f, FontStyle.Bold),
            Location = new Point(13, 25)
        };
        tarjeta.Controls.Add(etiquetaTitulo);
        tarjeta.Controls.Add(etiquetaValor);
        contenedor.Controls.Add(tarjeta);
        return etiquetaValor;
    }

    private Control CrearBarraHerramientas()
    {
        var barra = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = ColorFondo,
            Padding = new Padding(24, 9, 24, 8),
            Margin = Padding.Empty
        };

        _botonPausar = CrearBoton("Pausar monitoreo", 158);
        Button botonLogs = CrearBoton("Abrir carpeta de logs", 162);
        Button botonConfiguracion = CrearBoton("Abrir configuración", 150);
        Button botonLimpiar = CrearBoton("Limpiar vista", 110);
        botonLogs.Click += (_, _) => AbrirCarpetaLogs();
        botonConfiguracion.Click += (_, _) => AbrirConfiguracion();
        botonLimpiar.Click += (_, _) => LimpiarVista();

        var etiquetaFiltro = new Label
        {
            Text = "Categoría:",
            AutoSize = true,
            ForeColor = ColorTextoSecundario,
            Margin = new Padding(8, 10, 2, 0)
        };
        _filtroCategoria = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            Width = 118,
            BackColor = ColorTarjeta,
            ForeColor = ColorTexto,
            Margin = new Padding(0, 5, 6, 0)
        };
        _filtroCategoria.Items.AddRange(["Todos", "PowerShell", "SSH", "Sistema"]);
        _filtroCategoria.SelectedIndex = 0;

        _casillaSoloAlertas = new CheckBox
        {
            Text = "Solo alertas",
            AutoSize = true,
            ForeColor = ColorTexto,
            BackColor = Color.Transparent,
            Margin = new Padding(8, 8, 0, 0)
        };

        barra.Controls.Add(_botonPausar);
        barra.Controls.Add(botonLogs);
        barra.Controls.Add(botonConfiguracion);
        barra.Controls.Add(botonLimpiar);
        barra.Controls.Add(etiquetaFiltro);
        barra.Controls.Add(_filtroCategoria);
        barra.Controls.Add(_casillaSoloAlertas);
        return barra;
    }

    private static Button CrearBoton(string texto, int ancho)
    {
        var boton = new Button
        {
            Text = texto,
            Width = ancho,
            Height = 32,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(30, 41, 59),
            ForeColor = ColorTexto,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand,
            TabStop = false,
            UseVisualStyleBackColor = false
        };
        boton.FlatAppearance.BorderSize = 1;
        boton.FlatAppearance.BorderColor = Color.FromArgb(51, 65, 85);
        boton.FlatAppearance.MouseOverBackColor = Color.FromArgb(51, 65, 85);
        boton.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
        return boton;
    }

    private Control CrearContenido()
    {
        var contenido = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ColorFondo,
            Padding = new Padding(24, 6, 24, 8),
            Margin = Padding.Empty
        };
        contenido.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        contenido.RowStyles.Add(new RowStyle(SizeType.Percent, 64f));
        contenido.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        _rejilla = new DataGridView
        {
            Dock = DockStyle.Fill,
            BackgroundColor = ColorRejilla,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(24, 36, 56),
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AllowUserToOrderColumns = false,
            ReadOnly = true,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoGenerateColumns = false,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeight = 34,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            ShowCellToolTips = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        _rejilla.RowTemplate.Height = 30;
        _rejilla.ColumnHeadersDefaultCellStyle.BackColor = ColorTarjeta;
        _rejilla.ColumnHeadersDefaultCellStyle.ForeColor = ColorTextoSecundario;
        _rejilla.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _rejilla.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        _rejilla.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 0, 0);
        _rejilla.ColumnHeadersDefaultCellStyle.SelectionBackColor = ColorTarjeta;
        _rejilla.DefaultCellStyle.BackColor = ColorRejilla;
        _rejilla.DefaultCellStyle.ForeColor = ColorTexto;
        _rejilla.DefaultCellStyle.SelectionBackColor = Color.FromArgb(30, 58, 95);
        _rejilla.DefaultCellStyle.SelectionForeColor = Color.White;
        _rejilla.DefaultCellStyle.Font = new Font("Segoe UI", 9f);
        _rejilla.DefaultCellStyle.Padding = new Padding(6, 0, 0, 0);

        AgregarColumna("hora", "HORA", 82);
        AgregarColumna("categoria", "CATEGORÍA", 96);
        AgregarColumna("nivel", "NIVEL", 100);
        AgregarColumna("titulo", "TÍTULO", 0, DataGridViewAutoSizeColumnMode.Fill, 42f);
        AgregarColumna("proceso", "PROCESO", 150);
        AgregarColumna("detalle", "DETALLE", 0, DataGridViewAutoSizeColumnMode.Fill, 38f);

        var panelDetalle = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = ColorFondo,
            Margin = Padding.Empty
        };
        panelDetalle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panelDetalle.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));
        panelDetalle.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var etiquetaDetalle = new Label
        {
            Text = "DETALLE DEL EVENTO",
            Dock = DockStyle.Fill,
            ForeColor = ColorTextoSecundario,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(2, 0, 0, 0)
        };
        _detalle = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(8, 14, 26),
            ForeColor = ColorTexto,
            Font = new Font("Consolas", 9.5f),
            BorderStyle = BorderStyle.FixedSingle,
            Text = "Seleccione un evento para ver su detalle completo.",
            MaxLength = 100000
        };
        panelDetalle.Controls.Add(etiquetaDetalle, 0, 0);
        panelDetalle.Controls.Add(_detalle, 0, 1);

        contenido.Controls.Add(_rejilla, 0, 0);
        contenido.Controls.Add(panelDetalle, 0, 1);
        return contenido;
    }

    private void AgregarColumna(
        string nombre,
        string encabezado,
        int ancho,
        DataGridViewAutoSizeColumnMode modo = DataGridViewAutoSizeColumnMode.None,
        float peso = 0f)
    {
        var columna = new DataGridViewTextBoxColumn
        {
            Name = nombre,
            HeaderText = encabezado,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            AutoSizeMode = modo,
            Width = ancho
        };
        if (modo == DataGridViewAutoSizeColumnMode.Fill) columna.FillWeight = peso;
        _rejilla.Columns.Add(columna);
    }

    private Control CrearBarraEstado()
    {
        var barra = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = ColorFondoPanel,
            Padding = new Padding(24, 0, 24, 0),
            Margin = Padding.Empty
        };
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43f));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33f));
        barra.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));

        _etiquetaRegistroEventos = CrearEtiquetaEstado("Registro de eventos PowerShell: Iniciando…");
        _etiquetaDiagnostico = CrearEtiquetaEstado("Diagnóstico: sin errores");
        _etiquetaRutaLogs = CrearEtiquetaEstado("Logs: —");
        barra.Controls.Add(_etiquetaRegistroEventos, 0, 0);
        barra.Controls.Add(_etiquetaDiagnostico, 1, 0);
        barra.Controls.Add(_etiquetaRutaLogs, 2, 0);
        return barra;
    }

    private static Label CrearEtiquetaEstado(string texto) => new()
    {
        Text = texto,
        Dock = DockStyle.Fill,
        ForeColor = ColorTextoSecundario,
        Font = new Font("Segoe UI", 8f),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        UseMnemonic = false
    };

    private void CrearBandeja()
    {
        _menuBandeja = new ContextMenuStrip();
        var itemAbrir = new ToolStripMenuItem("Abrir panel");
        itemAbrir.Font = new Font(itemAbrir.Font, FontStyle.Bold);
        itemAbrir.Click += (_, _) => MostrarPanel();

        _itemPausar = new ToolStripMenuItem("Pausar monitoreo");
        _itemPausar.Click += (_, _) => AlternarPausa();

        var itemLogs = new ToolStripMenuItem("Abrir carpeta de logs");
        itemLogs.Click += (_, _) => AbrirCarpetaLogs();

        var itemConfiguracion = new ToolStripMenuItem("Abrir configuración");
        itemConfiguracion.Click += (_, _) => AbrirConfiguracion();

        var itemSalir = new ToolStripMenuItem("Salir");
        itemSalir.Click += (_, _) => SalirAplicacion();

        _menuBandeja.Items.Add(itemAbrir);
        _menuBandeja.Items.Add(new ToolStripSeparator());
        _menuBandeja.Items.Add(_itemPausar);
        _menuBandeja.Items.Add(itemLogs);
        _menuBandeja.Items.Add(itemConfiguracion);
        _menuBandeja.Items.Add(new ToolStripSeparator());
        _menuBandeja.Items.Add(itemSalir);

        _iconoBandeja = new NotifyIcon
        {
            Icon = _icono,
            Text = "MonitorSSH — Iniciando",
            ContextMenuStrip = _menuBandeja,
            Visible = true
        };
        _iconoBandeja.DoubleClick += (_, _) => MostrarPanel();
        _iconoBandeja.BalloonTipClicked += (_, _) => MostrarPanel();
    }

    private void ConfigurarEventosMotor()
    {
        _motor.EventoProcesado += evento => EjecutarEnUi(() => RegistrarEvento(evento));
        _motor.Diagnostico += mensaje => EjecutarEnUi(() => ActualizarDiagnostico(mensaje));
        _motor.EstadoRegistroEventosCambiado += estado => EjecutarEnUi(() =>
        {
            _etiquetaRegistroEventos.Text = $"Registro de eventos PowerShell: {estado}";
            _etiquetaRegistroEventos.ForeColor = estado.StartsWith("Activo", StringComparison.OrdinalIgnoreCase)
                ? ColorVerde
                : estado.StartsWith("Desactivado", StringComparison.OrdinalIgnoreCase)
                    ? ColorTextoSecundario
                    : ColorAmarillo;
        });
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        IniciarMonitoreo();
    }

    private void IniciarMonitoreo()
    {
        if (_motorIniciado) return;
        _motorIniciado = true;

        _etiquetaRutaLogs.Text = $"Logs: {_configuracion.DirectorioLogs}";
        try
        {
            _motor.Iniciar();
        }
        catch (Exception ex)
        {
            _motor.RegistrarDiagnostico($"No se pudo iniciar el monitoreo: {ex.Message}", esError: true);
            MessageBox.Show(this, "No se pudo iniciar el monitoreo: " + ex.Message, "MonitorSSH", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        _etiquetaRegistroEventos.Text = $"Registro de eventos PowerShell: {_motor.EstadoRegistroEventos}";
        ActualizarTextoBandeja();

        if (!string.IsNullOrWhiteSpace(_advertenciaConfiguracion))
        {
            _motor.RegistrarDiagnostico(_advertenciaConfiguracion, esError: true);
            MessageBox.Show(this, _advertenciaConfiguracion, "MonitorSSH — Configuración", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void EjecutarEnUi(Action accion)
    {
        if (IsDisposed || Disposing) return;
        try
        {
            if (InvokeRequired) BeginInvoke(accion);
            else accion();
        }
        catch (InvalidOperationException)
        {
            // La ventana se está cerrando o ya fue liberada (ObjectDisposedException deriva de InvalidOperationException).
        }
    }

    private void RegistrarEvento(EventoMonitor evento)
    {
        _eventos.Insert(0, evento);
        if (_eventos.Count > MaximoEventosMemoria) _eventos.RemoveRange(MaximoEventosMemoria, _eventos.Count - MaximoEventosMemoria);

        _contadorEventos++;
        if (evento.EsAlerta) _contadorAlertas++;
        if (evento.Categoria == CategoriaEvento.PowerShell) _contadorPowerShell++;
        if (evento.Categoria == CategoriaEvento.Ssh) _contadorSsh++;
        ActualizarContadores();

        if (CumpleFiltro(evento) && !_reconstruyendoRejilla) InsertarFila(evento);

        if (evento.EsAlerta)
        {
            ActualizarTextoBandeja();
            NotificarAlerta(evento);
        }
    }

    private void ActualizarContadores()
    {
        _etiquetaContadorEventos.Text = _contadorEventos.ToString("N0");
        _etiquetaContadorAlertas.Text = _contadorAlertas.ToString("N0");
        _etiquetaContadorPowerShell.Text = _contadorPowerShell.ToString("N0");
        _etiquetaContadorSsh.Text = _contadorSsh.ToString("N0");
    }

    private bool CumpleFiltro(EventoMonitor evento)
    {
        if (_casillaSoloAlertas.Checked && !evento.EsAlerta) return false;
        return _filtroCategoria.SelectedIndex switch
        {
            1 => evento.Categoria == CategoriaEvento.PowerShell,
            2 => evento.Categoria == CategoriaEvento.Ssh,
            3 => evento.Categoria == CategoriaEvento.Sistema,
            _ => true
        };
    }

    private void InsertarFila(EventoMonitor evento)
    {
        string hora = evento.MarcaTiempo.ToLocalTime().ToString("HH:mm:ss");
        string proceso = evento.Proceso ?? "—";
        string detalle = TextoUtil.Resumen(evento.Descripcion, 140);

        EventoMonitor? seleccionado = null;
        if (!_reconstruyendoRejilla && _rejilla.SelectedRows.Count > 0)
            seleccionado = _rejilla.SelectedRows[0].Tag as EventoMonitor;

        _rejilla.Rows.Insert(0,
            hora,
            evento.Categoria.ToString(),
            evento.Nivel.ToString(),
            evento.Titulo,
            proceso,
            detalle);
        DataGridViewRow fila = _rejilla.Rows[0];
        fila.Tag = evento;
        fila.Cells[1].Style.ForeColor = evento.Categoria switch
        {
            CategoriaEvento.PowerShell => ColorAzul,
            CategoriaEvento.Ssh => ColorAmarillo,
            _ => ColorTextoSecundario
        };
        fila.Cells[2].Style.ForeColor = evento.Nivel == NivelEvento.Informacion ? ColorTextoSecundario : ColorRojo;

        while (_rejilla.Rows.Count > MaximoFilasRejilla)
            _rejilla.Rows.RemoveAt(_rejilla.Rows.Count - 1);

        if (_reconstruyendoRejilla) return;

        // Conservar el evento seleccionado por el usuario aunque se inserten filas arriba;
        // si no había selección, mostrar el detalle del evento más reciente.
        if (seleccionado is not null)
        {
            DataGridViewRow? filaSeleccionada = null;
            foreach (DataGridViewRow candidata in _rejilla.Rows)
            {
                if (ReferenceEquals(candidata.Tag, seleccionado))
                {
                    filaSeleccionada = candidata;
                    break;
                }
            }
            filaSeleccionada ??= _rejilla.Rows[0];
            filaSeleccionada.Selected = true;
        }
        else if (_rejilla.SelectedRows.Count == 0)
        {
            _rejilla.Rows[0].Selected = true;
        }

        // La inserción de filas puede disparar SelectionChanged antes de asignar el Tag;
        // se refresca el detalle explícitamente para no dejar el panel desactualizado.
        MostrarDetalleSeleccionado();
    }

    private void ReconstruirRejilla()
    {
        if (_rejilla is null) return;
        _reconstruyendoRejilla = true;
        try
        {
            _rejilla.SuspendLayout();
            _rejilla.Rows.Clear();
            for (int i = _eventos.Count - 1; i >= 0; i--)
            {
                EventoMonitor evento = _eventos[i];
                if (!CumpleFiltro(evento)) continue;
                InsertarFila(evento);
                if (_rejilla.Rows.Count >= MaximoFilasRejilla) break;
            }
            _rejilla.ResumeLayout();
        }
        finally
        {
            _reconstruyendoRejilla = false;
        }

        if (_rejilla.Rows.Count > 0)
        {
            _rejilla.ClearSelection();
            _rejilla.Rows[0].Selected = true;
            MostrarDetalleSeleccionado();
        }
        else
        {
            _detalle.Text = "Seleccione un evento para ver su detalle completo.";
        }
    }

    private void MostrarDetalleSeleccionado()
    {
        if (_rejilla.SelectedRows.Count == 0 || _rejilla.SelectedRows[0].Tag is not EventoMonitor evento)
        {
            _detalle.Text = "Seleccione un evento para ver su detalle completo.";
            return;
        }
        _detalle.Text = FormatearDetalle(evento);
        _detalle.SelectionStart = 0;
        _detalle.SelectionLength = 0;
    }

    private static string FormatearDetalle(EventoMonitor evento)
    {
        var texto = new StringBuilder();
        texto.Append("Fecha: ").Append(evento.MarcaTiempo.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz")).AppendLine();
        texto.Append("Equipo: ").Append(evento.Equipo)
             .Append("    Categoría: ").Append(evento.Categoria)
             .Append("    Origen: ").Append(evento.Origen)
             .Append("    Nivel: ").Append(evento.Nivel)
             .Append("    Alerta: ").Append(evento.EsAlerta ? "Sí" : "No").AppendLine();
        texto.AppendLine();
        texto.Append("Título: ").AppendLine(evento.Titulo);
        texto.Append("Descripción: ").AppendLine(evento.Descripcion);
        texto.AppendLine();

        AgregarLineaDetalle(texto, "Proceso", CadenaProceso(evento));
        AgregarLineaDetalle(texto, "Usuario", evento.Usuario);
        AgregarLineaDetalle(texto, "Línea de comandos", evento.LineaComandos);
        AgregarLineaDetalle(texto, "Ruta del script", evento.RutaGuion);
        if (evento.IdEvento is int idEvento) AgregarLineaDetalle(texto, "Evento de Windows", idEvento.ToString());
        if (!string.IsNullOrWhiteSpace(evento.DireccionRemota))
        {
            AgregarLineaDetalle(texto, "Conexión",
                $"{evento.DireccionLocal}:{evento.PuertoLocal} -> {evento.DireccionRemota}:{evento.PuertoRemoto} ({evento.EstadoConexion ?? "sin estado"})");
        }

        if (!string.IsNullOrWhiteSpace(evento.Guion))
        {
            texto.AppendLine();
            texto.AppendLine(evento.IdEvento == 4104 ? "Bloque de script (evento 4104):" : "Comando decodificado / guion:");
            texto.AppendLine(TextoUtil.Recortar(evento.Guion, MaximoGuionDetalle));
        }

        return texto.ToString();
    }

    private static string? CadenaProceso(EventoMonitor evento)
    {
        if (string.IsNullOrWhiteSpace(evento.Proceso)) return null;
        string cadena = evento.Proceso;
        if (evento.ProcesoId is int pid) cadena += $" (PID {pid}";
        else return cadena;
        if (evento.ProcesoPadreId is int padre) cadena += $", PID padre {padre}";
        return cadena + ")";
    }

    private static void AgregarLineaDetalle(StringBuilder texto, string etiqueta, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return;
        texto.Append(etiqueta).Append(": ").AppendLine(valor);
    }

    private void ActualizarDiagnostico(MensajeDiagnostico mensaje)
    {
        if (_etiquetaDiagnostico is null) return;
        if (mensaje.Nivel == NivelDiagnostico.Error)
        {
            _etiquetaDiagnostico.Text = "Diagnóstico: " + TextoUtil.Resumen(mensaje.Mensaje, 58);
            _etiquetaDiagnostico.ForeColor = ColorRojo;
        }
        else
        {
            _etiquetaDiagnostico.Text = "Diagnóstico: sin errores";
            _etiquetaDiagnostico.ForeColor = ColorTextoSecundario;
        }
        _toolTip.SetToolTip(_etiquetaDiagnostico, mensaje.Mensaje);
    }

    private void NotificarAlerta(EventoMonitor evento)
    {
        if (!_configuracion.NotificacionesEscritorio) return;

        DateTime ahora = DateTime.UtcNow;
        TimeSpan ventana = TimeSpan.FromSeconds(_configuracion.SegundosEntreNotificaciones);
        if (ahora - _ultimaNotificacion >= ventana)
        {
            _alertasSuprimidas = 0;
            _temporizadorResumen.Stop();
            _ultimaNotificacion = ahora;
            MostrarGlobo(evento);
            return;
        }

        _alertasSuprimidas++;
        if (!_temporizadorResumen.Enabled)
        {
            double restante = Math.Max(1, (ventana - (ahora - _ultimaNotificacion)).TotalMilliseconds);
            _temporizadorResumen.Interval = (int)Math.Min(restante, int.MaxValue);
            _temporizadorResumen.Start();
        }
    }

    private void MostrarGlobo(EventoMonitor evento)
    {
        string titulo = evento.Categoria switch
        {
            CategoriaEvento.PowerShell => "MonitorSSH — Alerta de PowerShell",
            CategoriaEvento.Ssh => "MonitorSSH — Alerta de SSH",
            _ => "MonitorSSH — Alerta"
        };
        string texto = $"{evento.Titulo}: {TextoUtil.Resumen(evento.Descripcion, 230)}";
        if (texto.Length > 250) texto = texto[..247] + "…";

        MostrarGlobo(titulo, texto);
    }

    private void MostrarGlobo(string titulo, string texto)
    {
        _iconoBandeja.BalloonTipTitle = titulo;
        _iconoBandeja.BalloonTipText = texto;
        _iconoBandeja.BalloonTipIcon = ToolTipIcon.Warning;
        _iconoBandeja.ShowBalloonTip(6000);
        if (_configuracion.SonidoAlertas)
        {
            try { SystemSounds.Exclamation.Play(); } catch { /* sin sonido disponible */ }
        }
    }

    private void TemporizadorResumen_Tick(object? sender, EventArgs e)
    {
        _temporizadorResumen.Stop();
        int suprimidas = _alertasSuprimidas;
        if (suprimidas <= 0) return;
        _alertasSuprimidas = 0;
        _ultimaNotificacion = DateTime.UtcNow;
        MostrarGlobo(
            "MonitorSSH — Alertas",
            $"Se detectaron {suprimidas} alerta(s) adicional(es) durante los últimos segundos. Abra el panel de MonitorSSH para revisarlas.");
    }

    private void ActualizarTextoBandeja()
    {
        if (_iconoBandeja is null) return;
        string estado = _pausado ? "Pausado" : "Activo";
        string texto = $"MonitorSSH — {estado} | {_contadorAlertas} alertas";
        if (texto.Length > 63) texto = texto[..63];
        _iconoBandeja.Text = texto;
    }

    private void AlternarPausa()
    {
        _pausado = !_pausado;
        if (_pausado) _motor.Pausar();
        else _motor.Reanudar();

        _etiquetaEstado.Text = _pausado ? "● PAUSADO" : "● ACTIVO";
        _etiquetaEstado.ForeColor = _pausado ? ColorAmarillo : ColorVerde;
        _botonPausar.Text = _pausado ? "Reanudar monitoreo" : "Pausar monitoreo";
        _itemPausar.Text = _pausado ? "Reanudar monitoreo" : "Pausar monitoreo";
        ActualizarTextoBandeja();
    }

    private void LimpiarVista()
    {
        _eventos.Clear();
        _rejilla.Rows.Clear();
        _detalle.Text = "Seleccione un evento para ver su detalle completo.";
        _contadorEventos = 0;
        _contadorAlertas = 0;
        _contadorPowerShell = 0;
        _contadorSsh = 0;
        ActualizarContadores();
        ActualizarTextoBandeja();
    }

    private void AbrirCarpetaLogs()
    {
        try
        {
            Directory.CreateDirectory(_configuracion.DirectorioLogs);
            Process.Start(new ProcessStartInfo { FileName = _configuracion.DirectorioLogs, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo abrir la carpeta de logs: " + ex.Message, "MonitorSSH", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AbrirConfiguracion()
    {
        try
        {
            if (!File.Exists(_rutaConfiguracion))
            {
                CargadorConfiguracion.Guardar(_rutaConfiguracion, _configuracion);
            }
            Process.Start(new ProcessStartInfo { FileName = _rutaConfiguracion, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "No se pudo abrir la configuración: " + ex.Message, "MonitorSSH", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void MostrarPanel()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(MostrarPanel));
            return;
        }
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
    }

    private void SalirAplicacion()
    {
        if (_saliendo) return;
        _saliendo = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_saliendo && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_avisoBandejaMostrado && _configuracion.NotificacionesEscritorio)
            {
                _avisoBandejaMostrado = true;
                _iconoBandeja.BalloonTipTitle = "MonitorSSH";
                _iconoBandeja.BalloonTipText = "MonitorSSH sigue ejecutándose en segundo plano. Haga clic en el icono de la bandeja para abrir el panel.";
                _iconoBandeja.BalloonTipIcon = ToolTipIcon.Info;
                _iconoBandeja.ShowBalloonTip(4000);
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { _motor.Dispose(); } catch { /* liberación best-effort */ }
        try { _iconoBandeja.Visible = false; _iconoBandeja.Dispose(); } catch { }
        try { _menuBandeja.Dispose(); } catch { }
        try { _temporizadorResumen.Dispose(); } catch { }
        try { _toolTip.Dispose(); } catch { }
        base.OnFormClosed(e);
    }
}
