using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace DPI.Models.Clases
{
    public class WarehouseGeneticAlgorithmOLD
    {
        private Random random = new Random();

        public List<int> RunGeneticAlgorithm(
            List<int> salesData,
            List<int> orderData,
            List<int> weightData,
            List<int> warehouseLayout,
            decimal peso1,
            decimal peso2,
            decimal peso3,
            int[,] orderRelationships, // New parameter for product relationships
            int popSize = 100,
            int generations = 500)
        {
            int numProducts = salesData.Count;
            int numLocations = warehouseLayout.Count;

            if (numProducts > numLocations)
                throw new ArgumentException("The number of products cannot exceed the number of locations.");

            var population = InitializePopulation(popSize, numProducts);

            for (int g = 0; g < generations; g++)
            {
                var fitnesses = population.Select(ind => Fitness(ind, salesData, orderData, weightData, warehouseLayout, peso1, peso2, peso3, orderRelationships)).ToList();
                var newPopulation = new List<List<int>>();

                for (int i = 0; i < popSize / 2; i++)
                {
                    var parents = Selection(population, fitnesses);
                    var offspring = Crossover(parents[0], parents[1]);
                    newPopulation.Add(Mutation(offspring[0]));
                    newPopulation.Add(Mutation(offspring[1]));
                }

                population = newPopulation;
            }

            var bestIndividual = population.OrderByDescending(ind => Fitness(ind, salesData, orderData, weightData, warehouseLayout, peso1, peso2, peso3, orderRelationships)).First();
            return bestIndividual;
        }

        private decimal Fitness(
            List<int> individual,
            List<int> salesData,
            List<int> orderData,
            List<int> weightData,
            List<int> warehouseLayout,
            decimal peso1,
            decimal peso2,
            decimal peso3,
            int[,] orderRelationships) // Include relationships in fitness calculation
        {
            decimal score = 0;

            // Base fitness calculation
            for (int i = 0; i < individual.Count; i++)
                score += (peso1 * salesData[i] + peso2 * orderData[i] + peso3 * weightData[i]) / Math.Max(warehouseLayout[individual[i]], 1);

            // Add a penalty/reward based on product relationships
            for (int i = 0; i < individual.Count; i++)
            {
                for (int j = i + 1; j < individual.Count; j++)
                {
                    int location1 = individual[i];
                    int location2 = individual[j];
                    int distance = Math.Abs(location1 - location2); // Distance between two locations

                    // Reward proximity for frequently ordered-together products
                    score -= orderRelationships[i, j] * distance;
                }
            }

            return score;
        }

        private List<List<int>> InitializePopulation(int popSize, int numProducts)
        {
            var population = new List<List<int>>();
            for (int i = 0; i < popSize; i++)
            {
                var individual = Enumerable.Range(0, numProducts).OrderBy(_ => random.Next()).ToList();
                population.Add(individual);
            }
            return population;
        }

        private List<List<int>> Selection(List<List<int>> population, List<decimal> fitnesses)
        {
            var selected = new List<List<int>>();
            for (int i = 0; i < 2; i++)
                selected.Add(population[RandomWeightedIndex(fitnesses)]);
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

        private List<List<int>> Crossover(List<int> parent1, List<int> parent2)
        {
            int length = parent1.Count;
            int[] offspring1 = Enumerable.Repeat(-1, length).ToArray();
            int[] offspring2 = Enumerable.Repeat(-1, length).ToArray();

            // Select two random crossover points
            int point1 = random.Next(length);
            int point2 = random.Next(length);

            // Ensure point1 is less than point2
            if (point1 > point2)
            {
                var temp = point1;
                point1 = point2;
                point2 = temp;
            }

            // Copy the segment between the points from parent1 to offspring1 and parent2 to offspring2
            for (int i = point1; i <= point2; i++)
            {
                offspring1[i] = parent1[i];
                offspring2[i] = parent2[i];
            }

            FillRemainingPositions(parent2, offspring1, point1, point2);
            FillRemainingPositions(parent1, offspring2, point1, point2);

            return new List<List<int>> { offspring1.ToList(), offspring2.ToList() };
        }

        private List<int> Mutation(List<int> individual, double mutationRate = 0.05)
        {
            if (random.NextDouble() < mutationRate)
            {
                // Selecciona dos índices aleatorios para intercambiar
                int index1 = random.Next(individual.Count);
                int index2 = random.Next(individual.Count);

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

            return individual;
        }


        private void FillRemainingPositions(List<int> sourceParent, int[] offspring, int start, int end)
        {
            int length = sourceParent.Count;
            for (int i = 0; i < length; i++)
            {
                // Skip indices within the crossover segment
                if (i >= start && i <= end) continue;

                foreach (var gene in sourceParent)
                {
                    if (!offspring.Contains(gene))
                    {
                        offspring[i] = gene;
                        break;
                    }
                }
            }
        }


        private void SwapGenes(List<int> offspring1, List<int> offspring2, int index)
        {
            int tempGene = offspring1[index];
            offspring1[index] = offspring2[index];
            offspring2[index] = tempGene;

            EnsureUniqueGenes(offspring1);
            EnsureUniqueGenes(offspring2);
        }

        private void EnsureUniqueGenes(List<int> individual)
        {
            // Logic to resolve duplicates

            // Ensures uniqueness

            return;

        }
    }
}