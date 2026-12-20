Nesta pasta estão a documentação e codigficação de um monitor para sensores de uma central meteorologica que estou construindo com base em um Esp32
/home/sorriso/dev/C/ESP32/RemoteSensor/Dev
A intenção agora é contruir um projeto em linguagem C# .net 11 e SGBD POSTGRES (na versão stavel mais recente disponivel) 
um projeto de um sistema para o Sensor Clima - Central de Monitoramento e Controle que lidará o consumo, a persistêcia e das mensagens enviadas pelo Esp32 e seu firmware RemoteSensor e
proverá as interfaces e apis a infraestrutura para o consumo e persistência adas mensagens no backend e uma interface Blazor que permitira o monitoramento dessas informaçoes de forma agradável iterativa e em tempo real
Cada sensor modelado em uma struct em c deve ter sua classe de entidade no nosso projeto c#

Abaixo algumas orientaçãoes pára criação do projeto
nesta pasta existe um script com o nome Tabelas. SQL avalien se ele é suficiente para suprir as necessidades do projeto, se houver alterações ou se for necessario criar mais estruturas para atender oa projeto
um arquivo Tabelas_novo.sql deve ser criado com os ajustes necessarios.
/home/sorriso/dev/pgsql/Script_Sensors
Ele tambem deve constar no repositorio do github quando abranch for criada, avalia a melhor forma de roganizar isso em temos de pasta para o projeto
p projeto e os fontes do banco devem ficar em na pasta
/home/sorriso/dev/dotnet/SensorClimaCMC

Um repositorio em meu github deverá ser publicado ao final, já a conexao configurada nesta maquina

## 2. Ambiente e Infraestrutura

- SO de desenvolvimento: Linux Fedora avaliar qual a atual versão e kernel
- Containers Docker: um para o banco de dados (PostgreSQL) e um para a aplicação (API) e Fila RabitMQ,
  orquestrados via `docker-compose.yml`
- SGBD: PostgreSQL versão estavel mais recente
- Runtime: .NET 11

## 3. Estrutura da Solução

Clean Architecture, uma pasta por projeto dentro da pasta da solução:

```
SensorClimaCMC/
├── SensorClimaCMC.sln
├── docker-compose.yml
├── CLAUDE.md
├── SensorClimaCMC.Domain/         # Entidades, enums, interfaces de domínio — sem dependências externas
├── SensorClimaCMC.Application/    # CQRS (MediatR), DTOs, Validators (FluentValidation), interfaces de repositório
├── SensorClimaCMC.Infrastructure/ # Implementação dos repositórios (Dapper), acesso a dados, migrations
├── SensorClimaCMC.API/            # Controllers, Middleware, Swagger, composition root
└── SensorClimaCMC.Tests/          # xUnit + Bogus
Diconei mais ramificações quando necessario
```
na estrutura da solução deve haver um porojeto do tipo Worker do .net, deve ser criado com o objetivo de permanecer consumindo as mensagens da fila do rabitMq configurada com o protocolo MQTT
utilize os padrões de  Outbox para gerenciar essa consumidor, receber a mensagem e persistíla no banco de dados postgres pelos repositorios disponiveis.


Toda a estrutura do  RabbitMQ (MQTT)  e sua fila deve ser contida  e considerado no docker e seu  compose da solução, quando eu implantar o projeto no servidor quero qu esta infraestrutura ja eteja disponivel
de forma transparente.

Gostaria de um projeto de frontend com Razor .net 11  se possivel usar essa skill do github: https://github.com/leonxlnx/taste-skill para ajudar a cria-la, instale tudo que for necessario
Deve incluir um painel com MOstradores(Gauges) termometro leituras para todos os sensores considere que esse projeto pode e deve fazer uso das API'S do projeto .net e 
gostaria que pudesse ser atualizados com dados em tempo real vindos do worker se possivel.
Cire os mecanismos e tudas as APIS que forme necessarias para alimentar o front no projet backend.


## 4. Controle de Versão (Git)

- Branch inicial: `main` — contém apenas a estrutura de pastas da solução
- A partir de `main`, criar 2 branches: `test`, `prd`
- **Todo desenvolvimento é feito e commitado na branch `test`**
- Promoção para `prd` ocorre via merge/PR a partir de `test`, nunca commit direto

## 5. Stack Técnica e Padrões

| Camada / Preocupação      | Escolha                                  |
|----------------------------|-------------------------------------------|
| SGBD                        | PostgreSQL                                |
| Runtime                     | .NET 11                                   |
| Acesso a dados               | Dapper (micro-ORM) — sem EF Core          |
| Padrão de persistência       | Repository Pattern                        |
| Padrão de aplicação          | CQRS com MediatR                          |
| Contrato de apresentação     | DTOs (mapeamento manual, **sem AutoMapper**) |
| Validação                    | FluentValidation                          |
| Documentação de API          | Swagger / OpenAPI                         |
| Logging                      | Serilog (logging estruturado)             |
| Testes                       | xUnit + Bogus (geração de massa de dados) |


**Nota:** mapeamento entre Entity ↔ DTO é feito manualmente (métodos de extensão ou
construtores), nunca via AutoMapper.
• Dependency Injection (DI): já faz parte do host do .NET; use Scoped para contextos por requisição, Transient para serviços leves sem estado e Singleton apenas para objetos thread-safe ou imutáveis (evitando captive dependencies).
• Options Pattern (IOptions<T> / IOptionsSnapshot<T>): organiza configurações tipadas e validações na subida da aplicação.
• Result Pattern: retorna sucesso ou falha explícita (código/mensagem) em casos de negócio esperados, evitando usar exceções para controle de fluxo.
• CQRS / Vertical Slices: separa comandos (escrita/validações) de consultas (leitura otimizada), reduzindo acoplamento em APIs maiores.
• Outbox / Idempotência / Retry: essenciais ao integrar mensageria, webhooks ou APIs externas para evitar duplicidade e perda de eventos.
• Inbox

dado esta descrição crie um novo plano de implementação em um Claude.md  na pasta /home/sorriso/dev/dotnet/SensorClimaCMC e executeo para implementar o plano criado.
Documentação do projeto e uma para instalação tambem deve ser criados assim como um readme.md para o projeto github





