using DPI.DAL.Repositorios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DPI.Models.Clases
{
    public class GeneticAlgorithm : GeneticAlgorithmBackground
    {
        

        protected override List<int> MutationByZones(List<int> individual, double mutationRate, int top20Percent)
        {
            var mutated = new List<int>(individual);

            // Mutación para la zona top 20%
            for (int i = 0; i < top20Percent; i++)
            {
                if (random.NextDouble() < mutationRate)
                {
                    int swapIndex = random.Next(Math.Max(0, i - 2), Math.Min(top20Percent, i + 3));
                    (mutated[i], mutated[swapIndex]) = (mutated[swapIndex], mutated[i]);
                }
            }

            // Mutación para la zona restante
            for (int i = top20Percent; i < individual.Count; i++)
            {
                if (random.NextDouble() < mutationRate)
                {
                    int swapIndex = random.Next(Math.Max(top20Percent, i - 2), Math.Min(individual.Count, i + 3));
                    (mutated[i], mutated[swapIndex]) = (mutated[swapIndex], mutated[i]);
                }
            }

            return mutated;
        }

        public List<Articulo> RunGeneticAlgorithm(
            UnidadTrabajoDPI Db,
            List<Articulo> articulos,
            decimal peso1,
            decimal peso2,
            decimal peso3,
            int corrVentas,
            int corrRelaciones,
            List<IndicadoresRelMixtas> orderRelationships,
            Action<string, int, int, List<int>> progressCallback,
            CancellationToken cancellationToken,
            PauseTokenSource pauseToken,
            decimal cant,
            int popSize,
            int generations,
            bool incluirSolInicial)
        {
            int numProducts = articulos.Count;
            //TODO: Valorar si es mejor tomar el 20% de la lista total de productos y si es el caso pasarlo como parámetro
            int top20Percent = (int)(numProducts * 0.2);


            // Ordenar artículos
            var sortedArticulos = articulos.OrderByDescending(a => a.ventas*peso1 + a.ordenes*peso2 + a.peso*peso3).ToList();
            Dictionary<int, Articulo> articulosDict = sortedArticulos.ToDictionary(a => a.id);

            //var population = InitializePopulation(popSize, numProducts);
            // Inicializar población con los artículos top 20% en las primeras posiciones
            var population = InitializePopulationWithTop20(popSize, sortedArticulos);

            
            if (incluirSolInicial)
            {
                // Crear individuo semilla ordenado (método k-ésimo)
                var seedIndividual = sortedArticulos.Select(a => a.id).ToList();

                // Reemplazar el primer individuo de la población con el k-ésimo
                // garantizando al menos la solución de ese método 
                if (population.Count > 0) population[0] = seedIndividual;
                else population.Add(seedIndividual);
            }

            // Variables para almacenar el mejor individuo global
            List<int> bestGlobalIndividual = new List<int>();
            decimal bestGlobalFitness = 0;
            int bestWhen = 0;

            try
            {
                for (int g = 0; g < generations; g++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException();
                    }

                    // Punto de pausa
                    pauseToken.Token.WaitWhilePaused(cancellationToken);
                    //// Si se reanudó después de pausa, actualizar estado
                    //string currentStatus = pauseToken.IsPaused ? "Cancelado" : "Reanudado";
                    //// Llamada al callback con estado de pausa
                    //int progress = (int)((g + 1) / (float)generations * 100);
                    //progressCallback(currentStatus, progress, g + 1, bestGlobalIndividual);

                    // ... (resto del código del bucle)
                    var fitnesses = population.Select(ind => Fitness(ind, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, orderRelationships, cant)).ToList();

                    var bestIndividualIndex = population
                        .Select((ind, idx) => (Individual: ind, Fitness: fitnesses[idx]))
                        .OrderByDescending(x => x.Fitness)
                        .First();

                    if (bestIndividualIndex.Fitness > bestGlobalFitness)
                    {
                        bestGlobalIndividual = new List<int>(bestIndividualIndex.Individual);
                        //bestGlobalIndividual = bestIndividualIndex.Individual.Select(position => articulos[position-1].id).ToList();

                        bestGlobalFitness = bestIndividualIndex.Fitness;
                        bestWhen = g;

                        Console.WriteLine($"{g}.   {string.Join(", ", bestIndividualIndex.Individual)}...{bestIndividualIndex.Fitness}...{fitnesses.Average()}");
                    }

                    //Console.WriteLine($"{g}.   {string.Join(", ", bestIndividualIndex.Individual)}...{bestIndividualIndex.Fitness}...{fitnesses.Average()}");



                    double mutationRate = g > 100000 ? 0.01 : 0.2;

                    var newPopulation = new List<List<int>>();
                    newPopulation.Add(bestGlobalIndividual); // Elitismo

                    while (newPopulation.Count < popSize)
                    {
                        var parents = Selection(population, fitnesses);
                        var offspring = CrossoverByZones(parents[0], parents[1], top20Percent);
                        newPopulation.Add(MutationByZones(offspring[0], mutationRate, top20Percent));
                        newPopulation.Add(MutationByZones(offspring[1], mutationRate, top20Percent));
                    }

                    population = newPopulation;

                    int progress = (int)((g + 1) / (float)generations * 100);
                    progressCallback("En progreso", progress, g + 1, bestGlobalIndividual);
                }

                // Aplicar búsqueda local al mejor individuo
                bestGlobalIndividual = LocalSearch(bestGlobalIndividual, articulosDict, orderRelationships, peso1, peso2, peso3, corrVentas, corrRelaciones, cant);

                //Console.WriteLine($"{generations + 1}.   {string.Join(", ", bestIndividualIndexLast.Individual)}...{bestIndividualIndexLast.Fitness}...{fitnessesLast.Average()}");

            }
            catch (OperationCanceledException)
            {
                //Console.WriteLine("Ejecución del algoritmo genético cancelada.");
            }
            catch (Exception e)
            {
                Console.WriteLine(e.Message);
            }
            finally
            {
                //Console.WriteLine($"El Mejor:   {string.Join(", ", bestGlobalIndividual)}...{bestGlobalFitness}...{bestWhen}");
                // Asignar ubicaciones a los artículos basándose en el mejor individuo global
                if (bestGlobalIndividual != null)
                {
                    //for (int i = 0; i < bestGlobalIndividual.Count; i++)
                    //{
                    //    articulos[i].ubicacion = warehouseLayout[bestGlobalIndividual[i] - 1];
                    //}

                    decimal prg = 0;
                    decimal inc = (decimal)100 / articulos.Count;

                    for (int i = 0; i < bestGlobalIndividual.Count; i++)
                    {
                        progressCallback("Guardando", (int)Math.Floor(prg), i + 1, bestGlobalIndividual);

                        int articuloId = bestGlobalIndividual[i];
                        if (articulosDict.TryGetValue(articuloId, out var articulo))
                        {
                            articulo.ubicacion = i + 1;
                            Db.ArticuloRepository.Update(articulo);
                        }
                        prg = prg + inc;
                    }

                    Db.Save();
                }

            }

            return articulos;

        }

        private List<int> LocalSearch(List<int> individual, Dictionary<int, Articulo> articulosDict,
            List<IndicadoresRelMixtas> relacionesFuertes, decimal peso1, decimal peso2, decimal peso3, int corrVentas, int corrRelaciones, decimal cant)
        {
            bool improved;
            do
            {
                improved = false;
                for (int i = 0; i < individual.Count - 1; i++)
                {
                    for (int j = i + 1; j < individual.Count; j++)
                    {
                        var newIndividual = new List<int>(individual);
                        (newIndividual[i], newIndividual[j]) = (newIndividual[j], newIndividual[i]);

                        if (Fitness(newIndividual, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, relacionesFuertes, cant) >
                            Fitness(individual, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, relacionesFuertes, cant))
                        {
                            individual = newIndividual;
                            improved = true;
                        }
                    }
                }
            } while (improved);

            return individual;
        }

    }

}