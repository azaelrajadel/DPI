using DPI.DAL.Repositorios;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Web;

namespace DPI.Models.Clases
{
    public class GeneticAlgorithmBackground
    {
        protected Random random = new Random();

        //public virtual List<Articulo> RunGeneticAlgorithm(
        //    UnidadTrabajoDPI Db,
        //    List<Articulo> articulos,
        //    decimal peso1,
        //    decimal peso2,
        //    decimal peso3,
        //    int corrVentas,
        //    int corrRelaciones,
        //    List<IndicadoresRelMixtas> orderRelationships,
        //    Action<string, int, int, List<int>> progressCallback,
        //    CancellationToken cancellationToken,
        //    decimal cant,
        //    int popSize,
        //    int generations,
        //    bool incluirSolInicial)
        //{
        //    int numProducts = articulos.Count;
        //    //TODO: Valorar si es mejor tomar el 20% de la lista total de productos y si es el caso pasarlo como parámetro
        //    int top20Percent = (int)(numProducts * 0.2);

            
        //    // Ordenar artículos por ventas de mayor a menor
        //    var sortedArticulos = articulos.OrderByDescending(a => a.ventas).ToList();
        //    Dictionary<int, Articulo> articulosDict = sortedArticulos.ToDictionary(a => a.id);

        //    //var population = InitializePopulation(popSize, numProducts);
        //    // Inicializar población con los artículos top 20% en las primeras posiciones
        //    var population = InitializePopulationWithTop20(popSize, sortedArticulos);

        //    if (incluirSolInicial)
        //    {
        //        // Crear individuo semilla ordenado por ventas (método k-ésimo)
        //        var seedIndividual = sortedArticulos.Select(a => a.id).ToList();

        //        // Reemplazar el primer individuo de la población con el k-ésimo
        //        // garantizando al menos la solución de ese método 
        //        if (population.Count > 0) population[0] = seedIndividual;
        //        else population.Add(seedIndividual);
        //    }

        //    // Variables para almacenar el mejor individuo global
        //    //List<int> bestGlobalIndividual = new List<int>(seedIndividual);
        //    //decimal bestGlobalFitness = Fitness(seedIndividual, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, orderRelationships, cant);
        //    List<int> bestGlobalIndividual = new List<int>();
        //    decimal bestGlobalFitness = 0;
        //    int bestWhen = 0;

        //    try
        //    {
                
        //        for (int g = 0; g < generations; g++)
        //        {
        //            // Verificar si se ha solicitado la cancelación
        //            if (cancellationToken.IsCancellationRequested)
        //            {
        //                throw new OperationCanceledException();
        //            }
        //            var fitnesses = population.Select(ind => Fitness(ind, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, orderRelationships, cant)).ToList();

        //            var bestIndividualIndex = population
        //                .Select((ind, idx) => (Individual: ind, Fitness: fitnesses[idx]))
        //                .OrderByDescending(x => x.Fitness)
        //                .First();

        //            if (bestIndividualIndex.Fitness > bestGlobalFitness)
        //            {
        //                bestGlobalIndividual = new List<int>(bestIndividualIndex.Individual);
        //                //bestGlobalIndividual = bestIndividualIndex.Individual.Select(position => articulos[position-1].id).ToList();

        //                bestGlobalFitness = bestIndividualIndex.Fitness;
        //                bestWhen = g;

        //                Console.WriteLine($"{g}.   {string.Join(", ", bestIndividualIndex.Individual)}...{bestIndividualIndex.Fitness}...{fitnesses.Average()}");
        //            }

        //            //Console.WriteLine($"{g}.   {string.Join(", ", bestIndividualIndex.Individual)}...{bestIndividualIndex.Fitness}...{fitnesses.Average()}");

        //            var newPopulation = new List<List<int>>();

        //            double mutationRate = g > 100000 ? 0.01 : 0.05;

        //            for (int i = 0; i < popSize / 2; i++)
        //            {
        //                //var parents = Selection(population, fitnesses);
        //                //var offspring = Crossover(parents[0], parents[1]);
        //                //newPopulation.Add(Mutation(offspring[0], mutationRate));
        //                //newPopulation.Add(Mutation(offspring[1], mutationRate));

        //                var parents = Selection(population, fitnesses);
        //                var offspring = CrossoverByZones(parents[0], parents[1], top20Percent);
        //                newPopulation.Add(MutationByZones(offspring[0], mutationRate, top20Percent));
        //                newPopulation.Add(MutationByZones(offspring[1], mutationRate, top20Percent));
        //            }

        //            population = newPopulation;

        //            int progress = (int)((g + 1) / (float)generations * 100);
        //            progressCallback("En progreso", progress, g + 1, bestGlobalIndividual);
        //        }

        //        var fitnessesLast = population.Select(ind => Fitness(ind, articulosDict, peso1, peso2, peso3, corrVentas, corrRelaciones, orderRelationships, cant)).ToList();
        //        var bestIndividualIndexLast = population
        //                .Select((ind, idx) => (Individual: ind, Fitness: fitnessesLast[idx]))
        //                .OrderByDescending(x => x.Fitness)
        //                .First();

        //        if (bestIndividualIndexLast.Fitness > bestGlobalFitness)
        //        {
        //            bestGlobalIndividual = new List<int>(bestIndividualIndexLast.Individual);
        //            //bestGlobalIndividual = bestIndividualIndexLast.Individual.Select(position => articulos[position-1].id).ToList();

        //            bestGlobalFitness = bestIndividualIndexLast.Fitness;
        //            bestWhen = generations + 1;
        //        }

        //        //Console.WriteLine($"{generations + 1}.   {string.Join(", ", bestIndividualIndexLast.Individual)}...{bestIndividualIndexLast.Fitness}...{fitnessesLast.Average()}");

        //    }
        //    catch (OperationCanceledException)
        //    {
        //        //Console.WriteLine("Ejecución del algoritmo genético cancelada.");
        //    }
        //    catch (Exception e)
        //    {
        //        Console.WriteLine(e.Message);
        //    }
        //    finally
        //    {
        //        //Console.WriteLine($"El Mejor:   {string.Join(", ", bestGlobalIndividual)}...{bestGlobalFitness}...{bestWhen}");
        //        // Asignar ubicaciones a los artículos basándose en el mejor individuo global
        //        if (bestGlobalIndividual != null)
        //        {
        //            //for (int i = 0; i < bestGlobalIndividual.Count; i++)
        //            //{
        //            //    articulos[i].ubicacion = warehouseLayout[bestGlobalIndividual[i] - 1];
        //            //}

        //            decimal prg = 0;
        //            decimal inc = (decimal)100 / articulos.Count;

        //            for (int i = 0; i < bestGlobalIndividual.Count; i++)
        //            {
        //                progressCallback("Guardando", (int)Math.Floor(prg), i+1, bestGlobalIndividual);         

        //                int articuloId = bestGlobalIndividual[i];
        //                if (articulosDict.TryGetValue(articuloId, out var articulo))
        //                {
        //                    articulo.ubicacion = i + 1;
        //                    Db.ArticuloRepository.Update(articulo);
        //                }
        //                prg = prg + inc;
        //            }

        //            Db.Save();
        //        }

        //    }

        //    return articulos;

        //}


        //protected List<int> Mutation(List<int> individual, double mutationRate = 0.05)
        //{
        //    if (random.NextDouble() < mutationRate)
        //    {
        //        // Selecciona dos índices aleatorios para intercambiar
        //        int index1 = random.Next(individual.Count);
        //        int index2 = random.Next(individual.Count);

        //        // Asegúrate de que los índices sean diferentes
        //        while (index1 == index2)
        //        {
        //            index2 = random.Next(individual.Count);
        //        }

        //        // Intercambia las ubicaciones entre los dos índices
        //        int temp = individual[index1];
        //        individual[index1] = individual[index2];
        //        individual[index2] = temp;
        //    }

        //    return individual;
        //}

        //protected List<List<int>> InitializePopulation(int popSize, int numProducts)
        //{
        //    var population = new List<List<int>>();
        //    for (int i = 0; i < popSize; i++)
        //    {
        //        var individual = Enumerable.Range(1, numProducts).OrderBy(_ => random.Next()).ToList();
        //        population.Add(individual);
        //    }
        //    return population;
        //}

        protected List<List<int>> Selection(List<List<int>> population, List<decimal> fitnesses)
        {
            var selected = new List<List<int>>();
            for (int i = 0; i < 2; i++)
            {
                selected.Add(population[RandomWeightedIndex(fitnesses)]);
            }
            
            return selected;
        }

        private int RandomWeightedIndex(List<decimal> weights)
        {
            decimal total = weights.Sum();
            decimal r = (decimal)random.NextDouble() * total;
            decimal cumulative = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                cumulative += weights[i];
                if (cumulative >= r) return i;
            }
            return weights.Count - 1;
        }

        protected decimal Fitness(
            List<int> individual,
            Dictionary<int, Articulo> articulosDict,
            decimal peso1,
            decimal peso2,
            decimal peso3,
            int corrVentas,
            int corrRelaciones,
            List<IndicadoresRelMixtas> relacionesFuertes,
            decimal cant)
        {
            
            decimal score = 0;
            decimal score1 = 0;
            int n = (int)Math.Round(individual.Count * cant / 100);

            // First part: Prioritize orders and sales in the first positions
            for (int i = 0; i < n; i++)
            {
                if (articulosDict.TryGetValue(individual[i], out var articulo))
                {
                    int ubicacion = i + 1;
                    score += (peso1 * articulo.ventas + peso2 * articulo.ordenes + peso3 * articulo.peso) /(decimal)corrVentas/ (decimal)ubicacion;
                }
            }

            // Segunda parte: Penalizar distancia entre productos relacionados
            foreach (var relacion in relacionesFuertes)
            {
                int index1 = individual.IndexOf(relacion.idArticuloA);
                int index2 = individual.IndexOf(relacion.idArticuloB);

                if (index1 != -1 && index2 != -1)
                {
                    int distancia = Math.Abs(index1 - index2);

                    // Penalizar basado en la fuerza de la relación
                    //score -= relacion.cantidad * distancia / n;
                    if (distancia != 0) // Evitar división por cero
                    {
                        score1 += (decimal)relacion.cantidad / corrRelaciones / distancia;
                    }
                }
            }
            score += score1;

            // Devolver el resultado
            return score;
        }




        protected List<List<int>> InitializePopulationWithTop20(int popSize, List<Articulo> sortedArticulos)
        {
            var population = new List<List<int>>();
            int numProducts = sortedArticulos.Count;
            int top20Percent = (int)(numProducts * 0.2);

            

            for (int i = 0; i < popSize; i++)
            {
                var individual = new List<int>();

                // Añadir los IDs del top 20% de artículos en orden aleatorio
                individual.AddRange(sortedArticulos.Take(top20Percent).Select(a => a.id).OrderBy(_ => random.Next()));

                // Añadir los IDs del resto de artículos en orden aleatorio
                individual.AddRange(sortedArticulos.Skip(top20Percent).Select(a => a.id).OrderBy(_ => random.Next()));

                population.Add(individual);
            }

            return population;
        }


        protected List<List<int>> CrossoverByZones(List<int> parent1, List<int> parent2, int top20Percent)
        {
            int length = parent1.Count;
            int[] offspring1 = Enumerable.Repeat(-1, length).ToArray();
            int[] offspring2 = Enumerable.Repeat(-1, length).ToArray();

            // Cruce para la zona top 20%
            CrossoverSegment(parent1, parent2, offspring1, offspring2, 0, top20Percent);

            // Cruce para la zona restante
            CrossoverSegment(parent1, parent2, offspring1, offspring2, top20Percent, length);

            return new List<List<int>> { offspring1.ToList(), offspring2.ToList() };
        }

        private void CrossoverSegment(List<int> parent1, List<int> parent2, int[] offspring1, int[] offspring2, int start, int end)
        {
            int segmentLength = end - start;
            int point1 = start + random.Next(segmentLength);
            int point2 = start + random.Next(segmentLength);

            if (point1 > point2)
                (point1, point2) = (point2, point1);

            for (int i = point1; i <= point2; i++)
            {
                offspring1[i] = parent1[i];
                offspring2[i] = parent2[i];
            }

            FillRemainingPositions(parent2, offspring1, start, end, point1, point2);
            FillRemainingPositions(parent1, offspring2, start, end, point1, point2);
        }

        private void FillRemainingPositions(List<int> parent, int[] offspring, int start, int end, int point1, int point2)
        {
            var usedValues = new HashSet<int>(offspring.Where(x => x != -1));
            int parentIndex = start;

            for (int i = start; i < end; i++)
            {
                if (i >= point1 && i <= point2) continue;

                while (usedValues.Contains(parent[parentIndex]))
                {
                    parentIndex++;
                    if (parentIndex == end) parentIndex = start;
                }

                offspring[i] = parent[parentIndex];
                usedValues.Add(parent[parentIndex]);
                parentIndex++;
                if (parentIndex == end) parentIndex = start;
            }
        }


        protected virtual  List<int> MutationByZones(List<int> individual, double mutationRate, int top20Percent)
        {
            var mutated = new List<int>(individual);

            // Mutación para la zona top 20%
            if (random.NextDouble() < mutationRate)
            {
                // Selecciona dos índices aleatorios para intercambiar
                int index1 = random.Next(top20Percent);
                int index2 = random.Next(top20Percent);

                // Asegúrate de que los índices sean diferentes
                while (index1 == index2)
                {
                    index2 = random.Next(individual.Count);
                }

                // Intercambia las ubicaciones entre los dos índices
                int temp = individual[index1];
                individual[index1] = individual[index2];
                individual[index2] = temp;
            }

            // Mutación para la zona restante
            if (random.NextDouble() < mutationRate)
            {
                // Selecciona dos índices aleatorios para intercambiar
                int index1 = random.Next(top20Percent, individual.Count);
                int index2 = random.Next(top20Percent, individual.Count);

                // Asegúrate de que los índices sean diferentes
                while (index1 == index2)
                {
                    index2 = random.Next(individual.Count);
                }

                // Intercambia las ubicaciones entre los dos índices
                int temp = individual[index1];
                individual[index1] = individual[index2];
                individual[index2] = temp;
            }
            
            return mutated;
        }
    }
}